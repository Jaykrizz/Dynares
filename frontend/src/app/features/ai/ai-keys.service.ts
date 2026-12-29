import { computed, inject, Injectable, linkedSignal } from '@angular/core';
import { aiKeyStorageName, clearAllAiKeys } from '../../core/ai-key-storage';
import { AuthService } from '../../core/auth.service';
import { AiError, AiRequest, findProvider, ProviderId, PROVIDERS } from './providers';

export type KeyStorage = 'session' | 'persistent';

interface StoredKeys {
  keys: Partial<Record<ProviderId, string>>;
  models: Partial<Record<ProviderId, string>>;
  selected: ProviderId | null;
}

interface KeyState extends StoredKeys {
  storage: KeyStorage;
}

const empty = (): KeyState => ({ keys: {}, models: {}, selected: null, storage: 'session' });

/** Holds the user's AI keys in this browser only. */
@Injectable({ providedIn: 'root' })
export class AiKeysService {
  private readonly auth = inject(AuthService);
  private readonly userId = computed(() => this.auth.user()?.id ?? null);
  private readonly state = linkedSignal<string | null, KeyState>({
    source: this.userId,
    computation: (id) => (id ? this.read(id) : empty()),
  });

  readonly storage = computed(() => this.state().storage);
  readonly configured = computed(() => PROVIDERS.filter((p) => !!this.state().keys[p.id]));
  readonly active = computed(() => {
    const { selected, keys } = this.state();
    return selected && keys[selected] ? (findProvider(selected) ?? null) : null;
  });

  has(id: ProviderId): boolean {
    return !!this.state().keys[id];
  }

  /** Shows only the last characters of a saved key. */
  hint(id: ProviderId): string {
    const key = this.state().keys[id];
    return key ? `••••${key.slice(-4)}` : '';
  }

  model(id: ProviderId): string {
    return this.state().models[id] || findProvider(id)!.defaultModel;
  }

  save(id: ProviderId, key: string): void {
    const value = key.trim();
    if (!value || /\s/.test(value) || !/^[\x21-\x7e]+$/.test(value)) {
      throw new AiError('Paste the API key without spaces.');
    }
    this.update((s) => ({
      ...s,
      keys: { ...s.keys, [id]: value },
      selected: s.selected && s.keys[s.selected] ? s.selected : id,
    }));
  }

  remove(id: ProviderId): void {
    this.update((s) => {
      const keys = { ...s.keys };
      const models = { ...s.models };
      delete keys[id];
      delete models[id];
      const selected =
        s.selected === id ? (PROVIDERS.find((p) => keys[p.id])?.id ?? null) : s.selected;
      return { ...s, keys, models, selected };
    });
  }

  select(id: ProviderId): void {
    if (this.has(id)) {
      this.update((s) => ({ ...s, selected: id }));
    }
  }

  setModel(id: ProviderId, model: string): void {
    this.update((s) => ({ ...s, models: { ...s.models, [id]: model.trim() } }));
  }

  setStorage(storage: KeyStorage): void {
    this.update((s) => ({ ...s, storage }));
  }

  /** Checks a typed key, or the saved one, with the provider. Returns the models it offers. */
  test(id: ProviderId, key?: string, signal?: AbortSignal): Promise<string[]> {
    const value = key?.trim() || this.state().keys[id];
    if (!value) {
      return Promise.reject(new AiError('Enter an API key first.'));
    }
    if (!/^[\x21-\x7e]+$/.test(value)) {
      return Promise.reject(new AiError('Paste the API key without spaces.'));
    }
    return findProvider(id)!.test(value, signal);
  }

  complete(request: AiRequest, signal?: AbortSignal): Promise<string> {
    const provider = this.active();
    if (!provider) {
      return Promise.reject(new AiError('Add an AI key in Settings first.'));
    }
    return provider.complete(
      this.state().keys[provider.id]!,
      this.model(provider.id),
      request,
      signal,
    );
  }

  private update(change: (s: KeyState) => KeyState): void {
    const id = this.userId();
    if (!id) {
      return;
    }
    const next = change(this.state());
    this.state.set(next);
    clearAllAiKeys(id);
    if (Object.keys(next.keys).length) {
      const { storage, ...stored } = next;
      const target = storage === 'persistent' ? localStorage : sessionStorage;
      target.setItem(aiKeyStorageName(id), JSON.stringify(stored));
    }
  }

  private read(id: string): KeyState {
    const name = aiKeyStorageName(id);
    const persistent = localStorage.getItem(name);
    const raw = persistent ?? sessionStorage.getItem(name);
    if (!raw) {
      return empty();
    }
    try {
      const data = JSON.parse(raw) as Partial<StoredKeys>;
      return {
        keys: data.keys ?? {},
        models: data.models ?? {},
        selected: data.selected ?? null,
        storage: persistent ? 'persistent' : 'session',
      };
    } catch {
      clearAllAiKeys(id);
      return empty();
    }
  }
}

import { Component, inject, signal, WritableSignal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AiKeysService } from './ai-keys.service';
import { AiError, ProviderId, PROVIDERS } from './providers';

interface ProviderUi {
  draft: string;
  busy: boolean;
  ok: string;
  error: string;
  models: string[];
}

@Component({
  selector: 'app-ai-settings',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './ai-settings.html',
  styleUrl: './ai-settings.scss',
})
export class AiSettings {
  protected readonly keys = inject(AiKeysService);
  protected readonly providers = PROVIDERS;
  protected readonly confirmingStorage = signal(false);
  protected readonly ui = Object.fromEntries(
    PROVIDERS.map((p) => [
      p.id,
      signal<ProviderUi>({ draft: '', busy: false, ok: '', error: '', models: [] }),
    ]),
  ) as Record<ProviderId, WritableSignal<ProviderUi>>;

  protected patch(id: ProviderId, change: Partial<ProviderUi>): void {
    this.ui[id].update((u) => ({ ...u, ...change }));
  }

  protected async save(id: ProviderId): Promise<void> {
    const draft = this.ui[id]().draft;
    try {
      this.keys.save(id, draft);
      this.patch(id, { draft: '' });
    } catch (e) {
      this.patch(id, { ok: '', error: message(e) });
      return;
    }
    await this.test(id);
  }

  protected async test(id: ProviderId): Promise<void> {
    this.patch(id, { busy: true, ok: '', error: '' });
    try {
      const models = await this.keys.test(id);
      this.patch(id, { ok: 'The key works.', models });
    } catch (e) {
      this.patch(id, { error: message(e) });
    } finally {
      this.patch(id, { busy: false });
    }
  }

  protected remove(id: ProviderId): void {
    this.keys.remove(id);
    this.patch(id, { draft: '', ok: '', error: '', models: [] });
  }

  protected keepOnDevice(): void {
    this.keys.setStorage('persistent');
    this.confirmingStorage.set(false);
  }
}

export const message = (e: unknown) =>
  e instanceof AiError ? e.message : 'Something went wrong. Please try again.';

import { HttpClient, HttpHeaders } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { clearAllAiKeys, clearSessionAiKeys } from './ai-key-storage';
import { apiUrl } from './api';

export interface UserProfile {
  id: string;
  email: string;
  displayName: string;
  emailConfirmed: boolean;
  createdAtUtc: string;
}

interface SessionResponse {
  accessToken: string;
  expiresAtUtc: string;
  user: UserProfile;
}

/** How the API is set up for accounts. */
export interface AuthSettings {
  requireEmailVerification: boolean;
  passwordResetAvailable: boolean;
}

/** Remembers that a session may exist. It holds no token. */
const SESSION_HINT = 'dynares.session';

const cookieRequest = {
  withCredentials: true,
  headers: new HttpHeaders({ 'X-DynaRes-Client': 'web' }),
};

function clearDrafts(userId: string | undefined): void {
  Object.keys(localStorage)
    .filter((key) => key.startsWith(`dynares.draft.${userId}.`))
    .forEach((key) => localStorage.removeItem(key));
}

/** Keeps the access token in memory only. The refresh token stays in an HttpOnly cookie. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly session = signal<SessionResponse | null>(null);
  private refreshing: Promise<boolean> | null = null;

  /** Null until loadSettings succeeds. */
  readonly settings = signal<AuthSettings | null>(null);
  readonly user = computed(() => this.session()?.user ?? null);
  readonly isSignedIn = computed(() => this.session() !== null);

  get accessToken(): string | null {
    return this.session()?.accessToken ?? null;
  }

  async loadSettings(): Promise<void> {
    try {
      this.settings.set(
        await firstValueFrom(this.http.get<AuthSettings>(apiUrl('/auth/settings'))),
      );
    } catch {
      // Pages work without this. The API still enforces the settings.
    }
  }

  /** Returns true when the API signed the user in, or false when they must verify their email. */
  async register(email: string, password: string, displayName: string): Promise<boolean> {
    const result = await firstValueFrom(
      this.http.post<SessionResponse | { message: string }>(
        apiUrl('/auth/register'),
        { email, password, displayName },
        cookieRequest,
      ),
    );
    if (!('accessToken' in result)) {
      return false;
    }
    this.setSession(result);
    return true;
  }

  verifyEmail(userId: string, token: string): Promise<unknown> {
    return this.post('/auth/verify-email', { userId, token });
  }

  resendVerification(email: string): Promise<unknown> {
    return this.post('/auth/resend-verification', { email });
  }

  forgotPassword(email: string): Promise<unknown> {
    return this.post('/auth/forgot-password', { email });
  }

  async resetPassword(userId: string, token: string, newPassword: string): Promise<void> {
    await this.post('/auth/reset-password', { userId, token, newPassword });
    this.setSession(null);
  }

  async login(email: string, password: string): Promise<void> {
    const session = await firstValueFrom(
      this.http.post<SessionResponse>(apiUrl('/auth/login'), { email, password }, cookieRequest),
    );
    this.setSession(session);
  }

  /** Restores the session after a page reload. */
  async restore(): Promise<void> {
    if (localStorage.getItem(SESSION_HINT)) {
      await this.refresh();
    }
  }

  refresh(): Promise<boolean> {
    this.refreshing ??= this.withRefreshLock(() => this.doRefresh()).finally(() => {
      this.refreshing = null;
    });
    return this.refreshing;
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post(apiUrl('/auth/logout'), null, cookieRequest));
    } finally {
      this.setSession(null);
    }
  }

  async updateProfile(displayName: string): Promise<void> {
    const user = await firstValueFrom(
      this.http.put<UserProfile>(apiUrl('/account/profile'), { displayName }),
    );
    this.session.update((s) => (s ? { ...s, user } : s));
  }

  async exportData(): Promise<Blob> {
    return firstValueFrom(this.http.get(apiUrl('/account/export'), { responseType: 'blob' }));
  }

  async deleteAllResumes(password: string): Promise<number> {
    const userId = this.user()?.id;
    const result = await firstValueFrom(
      this.http.delete<{ deleted: number }>(apiUrl('/account/resumes'), { body: { password } }),
    );
    clearDrafts(userId);
    return result.deleted;
  }

  async deleteAccount(password: string): Promise<void> {
    const userId = this.user()?.id;
    await firstValueFrom(this.http.delete(apiUrl('/account'), { body: { password } }));
    clearDrafts(userId);
    if (userId) {
      clearAllAiKeys(userId);
    }
    this.setSession(null);
    await this.logout().catch(() => undefined);
  }

  private setSession(session: SessionResponse | null): void {
    this.session.set(session);
    if (session) {
      localStorage.setItem(SESSION_HINT, '1');
    } else {
      localStorage.removeItem(SESSION_HINT);
      clearSessionAiKeys();
    }
  }

  private async doRefresh(): Promise<boolean> {
    try {
      const session = await firstValueFrom(
        this.http.post<SessionResponse>(apiUrl('/auth/refresh'), null, cookieRequest),
      );
      this.setSession(session);
      return true;
    } catch {
      this.setSession(null);
      return false;
    }
  }

  /** Lets only one browser tab refresh at a time, since each refresh token works once. */
  private withRefreshLock<T>(task: () => Promise<T>): Promise<T> {
    const locks = globalThis.navigator?.locks;
    return locks ? (locks.request('dynares-refresh', task) as Promise<T>) : task();
  }

  private post(path: string, body: unknown): Promise<unknown> {
    return firstValueFrom(this.http.post(apiUrl(path), body));
  }
}

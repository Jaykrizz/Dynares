import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { apiUrl } from '../../core/api';
import { AuthService } from '../../core/auth.service';
import { FormErrors, FormState } from '../../shared/form-state';

interface ResumeSummary {
  id: string;
  title: string;
}

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [RouterLink, FormErrors],
  template: `
    <section class="page stack">
      <div>
        <h1>Welcome, {{ auth.user()?.displayName }}</h1>
        <p class="muted">You are signed in as {{ auth.user()?.email }}.</p>
      </div>
      <div class="card stack">
        <h2>Your resumes</h2>
        <app-form-errors [errors]="state.errors()" />
        @if (resumes(); as list) {
          @for (resume of list; track resume.id) {
            <p>{{ resume.title }}</p>
          } @empty {
            <p class="muted">You have no resumes yet. Resume building is coming soon.</p>
          }
        } @else if (state.busy()) {
          <p class="muted">Loading…</p>
        }
      </div>
      <div>
        <a class="btn" routerLink="/settings">Account settings</a>
      </div>
    </section>
  `,
})
export class Dashboard {
  protected readonly auth = inject(AuthService);
  private readonly http = inject(HttpClient);
  protected readonly state = new FormState();
  protected readonly resumes = signal<ResumeSummary[] | null>(null);

  constructor() {
    void this.state.run(async () => {
      const page = await firstValueFrom(
        this.http.get<{ items: ResumeSummary[] }>(apiUrl('/resumes')),
      );
      this.resumes.set(page.items);
    });
  }
}

import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { emailValidators, FormErrors, FormState } from '../../shared/form-state';

@Component({
  selector: 'app-forgot-password',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, FormErrors],
  template: `
    <section class="card auth-card stack">
      <h1>Forgot your password?</h1>
      @if (auth.settings()?.passwordResetAvailable === false) {
        <p class="alert alert-error" role="status">
          Password reset is not available right now because email is not set up.
        </p>
      } @else if (sent()) {
        <p class="alert alert-success" role="status">
          If an account uses that email, a reset link is on its way.
        </p>
      } @else {
        <p class="muted">Enter your email and we will send you a link to reset your password.</p>
        <form class="stack" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <app-form-errors [errors]="state.errors()" />
          <div class="field">
            <label for="email">Email</label>
            <input
              id="email"
              class="input"
              type="email"
              formControlName="email"
              autocomplete="email"
            />
            @if (form.controls.email.invalid && form.controls.email.touched) {
              <span class="field-error">Enter a valid email address.</span>
            }
          </div>
          <button class="btn btn-primary btn-block" type="submit" [disabled]="state.busy()">
            Send reset link
          </button>
        </form>
      }
      <p class="small"><a routerLink="/login">Back to log in</a></p>
    </section>
  `,
})
export class ForgotPassword {
  protected readonly auth = inject(AuthService);
  protected readonly state = new FormState();
  protected readonly sent = signal(false);
  protected readonly form = inject(FormBuilder).nonNullable.group({ email: ['', emailValidators] });

  constructor() {
    void this.auth.loadSettings();
  }

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    await this.state.run(async () => {
      await this.auth.forgotPassword(this.form.getRawValue().email.trim());
      this.sent.set(true);
    });
  }
}

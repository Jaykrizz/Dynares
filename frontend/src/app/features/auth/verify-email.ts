import { Location } from '@angular/common';
import { afterNextRender, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { emailValidators, FormErrors, FormState } from '../../shared/form-state';

@Component({
  selector: 'app-verify-email',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, FormErrors],
  templateUrl: './verify-email.html',
})
export class VerifyEmail {
  protected readonly auth = inject(AuthService);
  private readonly query = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly status = signal<'verifying' | 'verified' | 'failed' | 'resend'>('resend');
  protected readonly state = new FormState();
  protected readonly resent = signal(false);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: [this.query.get('email') ?? '', emailValidators],
  });

  constructor() {
    void this.auth.loadSettings();
    const userId = this.query.get('userId');
    const token = this.query.get('token');
    if (userId && token) {
      const location = inject(Location);
      afterNextRender(() => location.replaceState('/verify-email'));
      void this.verify(userId, token);
    }
  }

  private async verify(userId: string, token: string): Promise<void> {
    this.status.set('verifying');
    await this.state.run(
      async () => {
        await this.auth.verifyEmail(userId, token);
        this.status.set('verified');
      },
      () => this.status.set('failed'),
    );
  }

  protected async resend(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    await this.state.run(async () => {
      await this.auth.resendVerification(this.form.getRawValue().email.trim());
      this.resent.set(true);
    });
  }
}

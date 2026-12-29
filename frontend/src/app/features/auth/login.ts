import { Component, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { errorCode } from '../../core/api';
import { safeReturnUrl } from '../../core/auth.guards';
import { AuthService } from '../../core/auth.service';
import { emailValidators, FormErrors, FormState } from '../../shared/form-state';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, FormErrors],
  templateUrl: './login.html',
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  readonly returnUrl = input<string>();
  readonly notice = input<string>();

  protected readonly state = new FormState();
  protected readonly unverified = signal<string | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', emailValidators],
    password: ['', Validators.required],
  });

  protected invalid(name: keyof typeof this.form.controls): boolean {
    const control = this.form.controls[name];
    return control.invalid && control.touched;
  }

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const { email, password } = this.form.getRawValue();
    this.unverified.set(null);
    await this.state.run(
      async () => {
        await this.auth.login(email.trim(), password);
        await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
      },
      (error) => {
        if (errorCode(error) === 'EmailNotConfirmed') {
          this.unverified.set(email.trim());
        }
      },
    );
  }
}

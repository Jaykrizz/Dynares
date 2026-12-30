import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import {
  emailValidators,
  FormErrors,
  FormState,
  matches,
  PASSWORD_HINT,
  passwordValidators,
} from '../../shared/form-state';

@Component({
  selector: 'app-signup',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, FormErrors],
  templateUrl: './signup.html',
})
export class Signup {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly state = new FormState();
  protected readonly hint = PASSWORD_HINT;
  protected readonly sentTo = signal<string | null>(null);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    displayName: ['', [Validators.required, Validators.maxLength(100), Validators.pattern(/\S/)]],
    email: ['', emailValidators],
    password: ['', passwordValidators],
    confirm: ['', [Validators.required, matches('password')]],
  });

  protected invalid(name: keyof typeof this.form.controls): boolean {
    const control = this.form.controls[name];
    return control.invalid && control.touched;
  }

  protected async submit(): Promise<void> {
    this.form.controls.confirm.updateValueAndValidity();
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const { displayName, email, password } = this.form.getRawValue();
    await this.state.run(async () => {
      if (await this.auth.register(email.trim(), password, displayName.trim())) {
        await this.router.navigateByUrl('/dashboard');
      } else {
        this.sentTo.set(email.trim());
      }
    });
  }
}

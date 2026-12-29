import { Location } from '@angular/common';
import { afterNextRender, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { errorCode } from '../../core/api';
import { AuthService } from '../../core/auth.service';
import {
  FormErrors,
  FormState,
  matches,
  PASSWORD_HINT,
  passwordValidators,
} from '../../shared/form-state';

@Component({
  selector: 'app-reset-password',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, FormErrors],
  templateUrl: './reset-password.html',
})
export class ResetPassword {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly query = inject(ActivatedRoute).snapshot.queryParamMap;
  private readonly userId = this.query.get('userId');
  private readonly token = this.query.get('token');

  protected readonly state = new FormState();
  protected readonly hint = PASSWORD_HINT;
  protected readonly badLink = signal(!this.userId || !this.token);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    password: ['', passwordValidators],
    confirm: ['', [Validators.required, matches('password')]],
  });

  constructor() {
    if (this.token) {
      const location = inject(Location);
      afterNextRender(() => location.replaceState('/reset-password'));
    }
  }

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
    await this.state.run(
      async () => {
        await this.auth.resetPassword(this.userId!, this.token!, this.form.getRawValue().password);
        await this.router.navigate(['/login'], { queryParams: { notice: 'reset' } });
      },
      (error) => {
        if (errorCode(error) === 'InvalidToken') {
          this.badLink.set(true);
        }
      },
    );
  }
}

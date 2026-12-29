import { Component, input, signal } from '@angular/core';
import { AbstractControl, ValidationErrors, ValidatorFn, Validators } from '@angular/forms';
import { errorMessages } from '../core/api';

export const PASSWORD_HINT =
  'At least 8 characters, with an uppercase letter, a lowercase letter, and a number.';

export const passwordValidators: ValidatorFn[] = [
  Validators.required,
  Validators.minLength(8),
  Validators.maxLength(128),
  Validators.pattern(/^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).*$/),
];

export const emailValidators: ValidatorFn[] = [
  Validators.required,
  Validators.email,
  Validators.maxLength(256),
];

export const matches =
  (other: string): ValidatorFn =>
  (control: AbstractControl): ValidationErrors | null => {
    const value = control.parent?.get(other)?.value;
    return value === undefined || value === control.value ? null : { mismatch: true };
  };

export class FormState {
  readonly busy = signal(false);
  readonly errors = signal<string[]>([]);

  async run(task: () => Promise<unknown>, onError?: (error: unknown) => void): Promise<void> {
    if (this.busy()) {
      return;
    }
    this.busy.set(true);
    this.errors.set([]);
    try {
      await task();
    } catch (error) {
      this.errors.set(errorMessages(error));
      onError?.(error);
    } finally {
      this.busy.set(false);
    }
  }
}

@Component({
  selector: 'app-form-errors',
  standalone: true,
  template: `
    @if (errors().length) {
      <div class="alert alert-error" role="alert">
        @if (errors().length === 1) {
          {{ errors()[0] }}
        } @else {
          <ul>
            @for (error of errors(); track error) {
              <li>{{ error }}</li>
            }
          </ul>
        }
      </div>
    }
  `,
  styles: ':host { display: contents; }',
})
export class FormErrors {
  readonly errors = input.required<string[]>();
}

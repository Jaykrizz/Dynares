import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { FormErrors, FormState } from '../../shared/form-state';
import { AiSettings } from '../ai/ai-settings';

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [ReactiveFormsModule, DatePipe, FormErrors, AiSettings],
  templateUrl: './settings.html',
  styleUrl: './settings.scss',
})
export class Settings {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly profileState = new FormState();
  protected readonly deleteState = new FormState();
  protected readonly saved = signal(false);
  protected readonly confirmingDelete = signal(false);

  protected readonly profileForm = this.fb.group({
    displayName: [
      this.auth.user()?.displayName ?? '',
      [Validators.required, Validators.maxLength(100), Validators.pattern(/\S/)],
    ],
  });

  protected readonly deleteForm = this.fb.group({ password: ['', Validators.required] });

  protected async save(): Promise<void> {
    this.saved.set(false);
    if (this.profileForm.invalid) {
      this.profileForm.markAllAsTouched();
      return;
    }
    await this.profileState.run(async () => {
      await this.auth.updateProfile(this.profileForm.getRawValue().displayName.trim());
      this.saved.set(true);
    });
  }

  protected cancelDelete(): void {
    this.confirmingDelete.set(false);
    this.deleteForm.reset();
    this.deleteState.errors.set([]);
  }

  protected async deleteAccount(): Promise<void> {
    if (this.deleteForm.invalid) {
      this.deleteForm.markAllAsTouched();
      return;
    }
    await this.deleteState.run(async () => {
      await this.auth.deleteAccount(this.deleteForm.getRawValue().password);
      await this.router.navigateByUrl('/');
    });
  }
}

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

  protected readonly exportState = new FormState();
  protected readonly clearState = new FormState();
  protected readonly confirmingClear = signal(false);
  protected readonly deletedCount = signal<number | null>(null);
  protected readonly clearForm = this.fb.group({ password: ['', Validators.required] });

  protected readonly deleteForm = this.fb.group({ password: ['', Validators.required] });

  constructor() {
    void this.auth.loadSettings();
  }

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

  protected async exportData(): Promise<void> {
    await this.exportState.run(async () => {
      const url = URL.createObjectURL(await this.auth.exportData());
      const link = document.createElement('a');
      link.href = url;
      link.download = 'dynares-data.json';
      document.body.append(link);
      link.click();
      link.remove();
      setTimeout(() => URL.revokeObjectURL(url), 30_000);
    });
  }

  protected startClear(): void {
    this.deletedCount.set(null);
    this.confirmingClear.set(true);
  }

  protected cancelClear(): void {
    this.confirmingClear.set(false);
    this.clearForm.reset();
    this.clearState.errors.set([]);
  }

  protected async clearResumes(): Promise<void> {
    if (this.clearForm.invalid) {
      this.clearForm.markAllAsTouched();
      return;
    }
    await this.clearState.run(async () => {
      const deleted = await this.auth.deleteAllResumes(this.clearForm.getRawValue().password);
      this.deletedCount.set(deleted);
      this.cancelClear();
    });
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

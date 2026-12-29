import { Component, computed, inject, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { EntryLayout, LIMITS, move, ResumeEntry } from '../resumes/resume.model';
import { endsBeforeStart, isValidUrl, normalizeUrl } from '../resumes/resume.validation';
import { CustomFields } from './custom-fields';
import { ResumeEditorStore } from './resume-editor.store';
import { TagInput } from './tag-input';

@Component({
  selector: 'app-entry-editor',
  standalone: true,
  imports: [FormsModule, CustomFields, TagInput],
  templateUrl: './entry-editor.html',
  styles: `
    .bullets {
      margin: 0;
      padding: 0;
      border: 0;
      gap: var(--space-2);
      min-width: 0;
    }
    .bullets legend {
      padding: 0;
      margin-bottom: var(--space-1);
      font-size: var(--text-sm);
      font-weight: 600;
    }
    textarea.bullet {
      min-height: 40px;
      height: 40px;
    }
  `,
})
export class EntryEditor {
  protected readonly store = inject(ResumeEditorStore);
  readonly entry = input.required<ResumeEntry>();
  readonly layout = input.required<EntryLayout>();
  readonly index = input.required<number>();
  readonly count = input.required<number>();
  readonly moved = output<number>();
  readonly removed = output<void>();

  protected readonly limits = LIMITS;
  protected readonly id = computed(() => `e-${this.entry().id}`);

  protected urlInvalid(): boolean {
    return !isValidUrl(this.entry().url);
  }

  protected datesInvalid(): boolean {
    const e = this.entry();
    return endsBeforeStart(e.startDate, e.endDate);
  }

  protected dateType(value: string | null): string {
    return value?.length === 4 ? 'text' : 'month';
  }

  protected setDate(key: 'startDate' | 'endDate', value: string): void {
    this.entry()[key] = value || null;
    this.store.changed();
  }

  protected setCurrent(current: boolean): void {
    const e = this.entry();
    e.isCurrent = current;
    if (current) {
      e.endDate = null;
    }
    this.store.changed();
  }

  protected fixUrl(): void {
    const e = this.entry();
    const url = normalizeUrl(e.url);
    if (url !== e.url) {
      e.url = url;
      this.store.changed();
    }
  }

  protected addBullet(): void {
    const e = this.entry();
    e.bullets.push('');
    this.store.changed();
    const id = `${this.id()}-b${e.bullets.length - 1}`;
    setTimeout(() => document.getElementById(id)?.focus());
  }

  protected setBullet(index: number, value: string): void {
    this.entry().bullets[index] = value;
    this.store.changed();
  }

  protected removeBullet(index: number): void {
    this.entry().bullets.splice(index, 1);
    this.store.changed();
  }

  protected moveBullet(index: number, delta: number): void {
    if (move(this.entry().bullets, index, delta)) {
      this.store.changed();
    }
  }
}

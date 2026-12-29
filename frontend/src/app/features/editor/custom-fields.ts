import { Component, inject, input } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  CUSTOM_FIELD_TYPES,
  CustomField,
  defaultCustomValue,
  LIMITS,
  move,
  newCustomField,
} from '../resumes/resume.model';
import { ResumeEditorStore } from './resume-editor.store';
import { TagInput } from './tag-input';

@Component({
  selector: 'app-custom-fields',
  standalone: true,
  imports: [FormsModule, TagInput],
  templateUrl: './custom-fields.html',
  styles: `
    :host {
      display: grid;
      gap: var(--space-3);
    }
    .custom-field {
      display: grid;
      gap: var(--space-2);
      padding: var(--space-3);
      border: 1px dashed var(--border);
      border-radius: var(--radius);
    }
    .custom-head {
      display: grid;
      grid-template-columns: 1fr 140px auto;
      align-items: end;
      gap: var(--space-2);
    }
    @media (max-width: 600px) {
      .custom-head {
        grid-template-columns: 1fr;
      }
    }
  `,
})
export class CustomFields {
  protected readonly store = inject(ResumeEditorStore);
  readonly fields = input.required<CustomField[]>();
  protected readonly types = CUSTOM_FIELD_TYPES;
  protected readonly limits = LIMITS;

  protected known(type: string): boolean {
    return this.types.some((t) => t.value === type);
  }

  protected add(): void {
    this.fields().push(newCustomField());
    this.store.changed();
  }

  protected remove(index: number): void {
    this.fields().splice(index, 1);
    this.store.changed();
  }

  protected move(index: number, delta: number): void {
    if (move(this.fields(), index, delta)) {
      this.store.changed();
    }
  }

  protected setType(field: CustomField, type: string): void {
    const previous = field.value;
    field.type = type;
    const textual = ['text', 'textarea', 'url'];
    field.value =
      typeof previous === 'string' && textual.includes(type) ? previous : defaultCustomValue(type);
    this.store.changed();
  }

  protected list(field: CustomField): unknown[] {
    if (!Array.isArray(field.value)) {
      field.value = [];
    }
    return field.value;
  }
}

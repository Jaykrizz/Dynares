import { Component, computed, inject, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { layoutFor, LIMITS, move, newEntry, ResumeSection } from '../resumes/resume.model';
import { CustomFields } from './custom-fields';
import { EntryEditor } from './entry-editor';
import { ResumeEditorStore } from './resume-editor.store';

@Component({
  selector: 'app-section-editor',
  standalone: true,
  imports: [FormsModule, CustomFields, EntryEditor],
  templateUrl: './section-editor.html',
  styles: `
    :host {
      display: grid;
      gap: var(--space-6);
    }
    textarea.summary {
      min-height: 200px;
    }
  `,
})
export class SectionEditor {
  protected readonly store = inject(ResumeEditorStore);
  readonly section = input.required<ResumeSection>();
  readonly removed = output<void>();

  protected readonly limits = LIMITS;
  protected readonly layout = computed(() => layoutFor(this.section().type));

  protected addEntry(): void {
    const entry = newEntry();
    this.section().entries.push(entry);
    this.store.changed();
    setTimeout(() => document.getElementById(`e-${entry.id}-title`)?.focus());
  }

  protected moveEntry(index: number, delta: number): void {
    if (move(this.section().entries, index, delta)) {
      this.store.changed();
    }
  }

  protected removeEntry(index: number): void {
    this.section().entries.splice(index, 1);
    this.store.changed();
  }
}

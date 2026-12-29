import { Component, inject, input } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { LIMITS } from '../resumes/resume.model';
import { ResumeEditorStore } from './resume-editor.store';

@Component({
  selector: 'app-tag-input',
  standalone: true,
  imports: [FormsModule],
  template: `
    <div class="field">
      <label [for]="inputId()">{{ label() }}</label>
      @if (tags().length) {
        <ul class="tags">
          @for (tag of tags(); track $index) {
            <li class="tag">
              {{ tag }}
              <button type="button" (click)="remove($index)" [attr.aria-label]="'Remove ' + tag">
                ×
              </button>
            </li>
          }
        </ul>
      }
      <div class="inline-row">
        <input
          [id]="inputId()"
          class="input"
          [(ngModel)]="draft"
          (keydown.enter)="$event.preventDefault(); add()"
          (blur)="add()"
          placeholder="Type and press Enter"
          [disabled]="tags().length >= max"
        />
        <button class="btn" type="button" (click)="add()">Add</button>
      </div>
    </div>
  `,
  styles: `
    .tags {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
      margin: 0 0 var(--space-1);
      padding: 0;
      list-style: none;
    }
    .tag {
      display: inline-flex;
      align-items: center;
      gap: var(--space-1);
      padding: var(--space-1) var(--space-1) var(--space-1) var(--space-3);
      border: 1px solid var(--primary);
      border-radius: 999px;
      font-size: var(--text-sm);
    }
    .tag button {
      border: 0;
      background: none;
      color: var(--text-muted);
      font: inherit;
      cursor: pointer;
    }
  `,
})
export class TagInput {
  private readonly store = inject(ResumeEditorStore);
  readonly inputId = input.required<string>();
  readonly label = input.required<string>();
  readonly tags = input.required<unknown[]>();
  protected readonly max = LIMITS.tags;
  protected draft = '';

  protected add(): void {
    const values = this.draft
      .split(',')
      .map((v) => v.trim().slice(0, LIMITS.tag))
      .filter(Boolean);
    this.draft = '';
    if (!values.length) {
      return;
    }
    const tags = this.tags();
    for (const value of values) {
      if (tags.length < this.max && !tags.includes(value)) {
        tags.push(value);
      }
    }
    this.store.changed();
  }

  protected remove(index: number): void {
    this.tags().splice(index, 1);
    this.store.changed();
  }
}

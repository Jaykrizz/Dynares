import { Component, computed, inject, input } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ResumeEditorStore } from '../editor/resume-editor.store';
import { CATALOG, findTemplate, ResolvedStyle, resolveStyle } from './template-catalog';

const STEP = 0.5;

@Component({
  selector: 'app-font-controls',
  standalone: true,
  imports: [FormsModule],
  host: { '[class.compact]': 'compact()' },
  template: `
    @let s = style();
    <fieldset class="font-controls" [disabled]="!!store.recoverable()">
      <legend class="sr-only">Font</legend>
      <div class="field font-field">
        <label [for]="prefix() + '-font'">Font style</label>
        <select
          class="input"
          [id]="prefix() + '-font'"
          [ngModel]="s.font"
          (ngModelChange)="set('font', $event)"
        >
          @for (group of groups(); track group.category) {
            <optgroup [label]="group.category">
              @for (font of group.fonts; track font) {
                <option [value]="font">{{ catalog.fonts[font].label }}</option>
              }
            </optgroup>
          }
        </select>
      </div>
      <div class="field size-field">
        <label [for]="prefix() + '-fontSize'">Font size</label>
        <div class="stepper">
          <button
            class="btn"
            type="button"
            aria-label="Smaller text"
            title="Smaller text"
            [disabled]="s.fontSize <= range()[0]"
            (click)="step(-1)"
          >
            −
          </button>
          <select
            class="input"
            [id]="prefix() + '-fontSize'"
            [ngModel]="s.fontSize"
            (ngModelChange)="set('fontSize', $event)"
          >
            @for (size of sizes(); track size) {
              <option [ngValue]="size">{{ size }} pt</option>
            }
          </select>
          <button
            class="btn"
            type="button"
            aria-label="Larger text"
            title="Larger text"
            [disabled]="s.fontSize >= range()[1]"
            (click)="step(1)"
          >
            +
          </button>
        </div>
      </div>
    </fieldset>
  `,
  styles: `
    :host {
      display: block;
      min-width: 0;
    }
    .font-controls {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
      gap: var(--space-4);
      min-width: 0;
      margin: 0;
      padding: 0;
      border: 0;
    }
    .stepper {
      display: flex;
      gap: var(--space-1);
    }
    .stepper .btn {
      flex: none;
      width: 40px;
      padding: 0;
    }
    .stepper select {
      flex: 1;
      min-width: 0;
    }
    :host(.compact) .font-controls {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2) var(--space-4);
    }
    :host(.compact) .field {
      display: flex;
      align-items: center;
      gap: var(--space-2);
      min-width: 0;
    }
    :host(.compact) .font-field {
      flex: 1 1 220px;
    }
    :host(.compact) label {
      white-space: nowrap;
    }
    :host(.compact) .input,
    :host(.compact) .stepper .btn {
      min-height: 34px;
      font-size: var(--text-sm);
    }
    :host(.compact) .input {
      padding-block: var(--space-1);
    }
    :host(.compact) .stepper .btn {
      width: 34px;
    }
  `,
})
export class FontControls {
  readonly prefix = input('d');
  readonly compact = input(false);

  protected readonly store = inject(ResumeEditorStore);
  protected readonly catalog = CATALOG;
  private readonly template = computed(() => findTemplate(this.store.document()?.templateKey));
  protected readonly style = computed(
    () => this.store.document()?.style ?? resolveStyle(this.template()),
  );
  protected readonly range = computed(() => this.template().limits.fontSize);

  protected readonly groups = computed(() => {
    const groups = new Map<string, string[]>();
    for (const font of this.template().limits.fonts) {
      const category = CATALOG.fonts[font].category;
      groups.set(category, [...(groups.get(category) ?? []), font]);
    }
    return [...groups].map(([category, fonts]) => ({ category, fonts }));
  });

  protected readonly sizes = computed(() => {
    const [min, max] = this.range();
    const sizes: number[] = [];
    for (let size = min; size <= max; size += STEP) {
      sizes.push(size);
    }
    const current = this.style().fontSize;
    if (!sizes.includes(current)) {
      sizes.push(current);
      sizes.sort((a, b) => a - b);
    }
    return sizes;
  });

  protected set<K extends 'font' | 'fontSize'>(key: K, value: ResolvedStyle[K]): void {
    const content = this.store.resume()!.content;
    content.style = { ...content.style, [key]: value };
    this.store.changed();
  }

  protected step(direction: 1 | -1): void {
    const [min, max] = this.range();
    const next = Math.round((this.style().fontSize + direction * STEP) * 2) / 2;
    this.set('fontSize', Math.min(max, Math.max(min, next)));
  }
}

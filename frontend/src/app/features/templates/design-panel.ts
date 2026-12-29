import { Component, computed, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ResumeEditorStore } from '../editor/resume-editor.store';
import { move } from '../resumes/resume.model';
import {
  adaptStyle,
  CATALOG,
  findTemplate,
  Range,
  ResolvedStyle,
  resolveStyle,
} from './template-catalog';

type NumericKey = 'fontSize' | 'lineHeight' | 'sectionSpacing' | 'marginMm';

@Component({
  selector: 'app-design-panel',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './design-panel.html',
  styleUrl: './design-panel.scss',
})
export class DesignPanel {
  protected readonly store = inject(ResumeEditorStore);
  protected readonly catalog = CATALOG;
  protected readonly pageSizes = Object.entries(CATALOG.pageSizes);

  protected readonly template = computed(() => findTemplate(this.store.document()?.templateKey));
  protected readonly style = computed(() => {
    const doc = this.store.document();
    return doc?.style ?? resolveStyle(this.template());
  });

  protected readonly sliders: { key: NumericKey; label: string; step: number; unit: string }[] = [
    { key: 'fontSize', label: 'Text size', step: 0.5, unit: ' pt' },
    { key: 'lineHeight', label: 'Line spacing', step: 0.05, unit: '' },
    { key: 'sectionSpacing', label: 'Section spacing', step: 1, unit: ' pt' },
    { key: 'marginMm', label: 'Margins', step: 1, unit: ' mm' },
  ];

  protected range(key: NumericKey): Range {
    return this.template().limits[key];
  }

  protected chooseTemplate(key: string): void {
    const resume = this.store.resume()!;
    resume.templateKey = key;
    resume.content.style = adaptStyle(findTemplate(key), resume.content.style);
    this.store.changed();
  }

  protected set<K extends keyof ResolvedStyle>(key: K, value: ResolvedStyle[K]): void {
    const content = this.store.resume()!.content;
    content.style = { ...content.style, [key]: value };
    this.store.changed();
  }

  protected setNumber(key: NumericKey, value: string | number): void {
    const [min, max] = this.range(key);
    const n = Math.round(Number(value) * 100) / 100;
    this.set(key, Math.min(max, Math.max(min, n)));
  }

  protected reset(): void {
    this.store.resume()!.content.style = null;
    this.store.changed();
  }

  protected moveSection(index: number, delta: number): void {
    if (move(this.store.resume()!.content.sections, index, delta)) {
      this.store.changed();
    }
  }
}

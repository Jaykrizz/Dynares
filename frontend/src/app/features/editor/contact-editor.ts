import { Component, inject, input } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ContactInfo, ContactLink, LIMITS, newId } from '../resumes/resume.model';
import { isValidUrl, normalizeUrl } from '../resumes/resume.validation';
import { CustomFields } from './custom-fields';
import { ResumeEditorStore } from './resume-editor.store';

@Component({
  selector: 'app-contact-editor',
  standalone: true,
  imports: [FormsModule, CustomFields],
  templateUrl: './contact-editor.html',
  styles: `
    :host {
      display: grid;
      gap: var(--space-6);
    }
  `,
})
export class ContactEditor {
  protected readonly store = inject(ResumeEditorStore);
  readonly contact = input.required<ContactInfo>();
  protected readonly limits = LIMITS;
  protected readonly isValidUrl = isValidUrl;

  protected addLink(): void {
    this.contact().links.push({ id: newId(), label: '', url: '' });
    this.store.changed();
  }

  protected removeLink(index: number): void {
    this.contact().links.splice(index, 1);
    this.store.changed();
  }

  protected fixUrl(link: ContactLink): void {
    const url = normalizeUrl(link.url);
    if (url !== link.url) {
      link.url = url;
      this.store.changed();
    }
  }
}

import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { errorMessages } from '../../core/api';
import { BeforeLogout } from '../../core/auth.guards';
import { AuthService } from '../../core/auth.service';
import { FormErrors } from '../../shared/form-state';
import { AiAssistantStore } from '../ai/ai-assistant.store';
import { AiPanel } from '../ai/ai-panel';
import { LIMITS, move, newCustomSection, ResumeSection } from '../resumes/resume.model';
import { DesignPanel } from '../templates/design-panel';
import { FontControls } from '../templates/font-controls';
import { ResumePreview } from '../templates/resume-preview';
import { ContactEditor } from './contact-editor';
import { DownloadButtons } from './download-buttons';
import { ResumeEditorStore } from './resume-editor.store';
import { SectionEditor } from './section-editor';

@Component({
  selector: 'app-editor',
  standalone: true,
  imports: [
    RouterLink,
    FormsModule,
    DatePipe,
    FormErrors,
    ContactEditor,
    SectionEditor,
    DesignPanel,
    FontControls,
    ResumePreview,
    DownloadButtons,
    AiPanel,
  ],
  providers: [ResumeEditorStore, AiAssistantStore],
  templateUrl: './editor.html',
  styleUrl: './editor.scss',
  host: {
    '(window:beforeunload)': 'onBeforeUnload($event)',
    '(document:visibilitychange)': 'onHide()',
  },
})
export class Editor {
  readonly store = inject(ResumeEditorStore);
  private readonly auth = inject(AuthService);
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id')!;

  protected readonly limits = LIMITS;
  protected readonly loading = signal(true);
  protected readonly loadErrors = signal<string[]>([]);
  protected readonly selected = signal('contact');
  protected readonly addingSection = signal(false);
  protected readonly view = signal<'edit' | 'preview'>('edit');
  protected readonly zoom = signal<number | null>(null);
  protected readonly downloadError = signal<string | null>(null);
  protected newSectionTitle = '';

  protected readonly issueAreas = computed(() => new Set(this.store.issues().map((i) => i.area)));

  constructor() {
    const beforeLogout = inject(BeforeLogout);
    beforeLogout.handler = () => this.store.flush();
    inject(DestroyRef).onDestroy(() => (beforeLogout.handler = null));
    void this.load();
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.loadErrors.set([]);
    try {
      await this.store.load(this.id);
    } catch (error) {
      this.loadErrors.set(
        error instanceof HttpErrorResponse && error.status === 404
          ? ['This resume could not be found.']
          : errorMessages(error),
      );
    } finally {
      this.loading.set(false);
    }
  }

  protected current(): ResumeSection | undefined {
    return this.store.resume()?.content.sections.find((s) => s.id === this.selected());
  }

  protected readonly onContact = computed(
    () => !this.current() && this.selected() !== 'design' && this.selected() !== 'ai',
  );

  protected select(id: string): void {
    this.selected.set(id);
  }

  protected moveSection(index: number, delta: number): void {
    if (move(this.sections(), index, delta)) {
      this.store.changed();
    }
  }

  protected toggleSection(section: ResumeSection): void {
    section.visible = !section.visible;
    this.store.changed();
  }

  protected addSection(): void {
    const title = this.newSectionTitle.trim();
    if (!title) {
      return;
    }
    const section = newCustomSection(title);
    this.sections().push(section);
    this.newSectionTitle = '';
    this.addingSection.set(false);
    this.selected.set(section.id);
    this.store.changed();
  }

  protected removeSection(section: ResumeSection): void {
    if (!confirm(`Delete the "${section.title || 'Untitled'}" section and everything in it?`)) {
      return;
    }
    const sections = this.sections();
    sections.splice(sections.indexOf(section), 1);
    this.selected.set('contact');
    this.store.changed();
  }

  async canLeave(): Promise<boolean> {
    if (!this.store.dirty() || !this.auth.isSignedIn()) {
      return true;
    }
    if (await this.store.flush()) {
      return true;
    }
    return confirm(
      'Some changes are not saved yet. They will be kept on this device so you can restore them later. Leave anyway?',
    );
  }

  protected onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.store.dirty()) {
      void this.store.flush();
      event.preventDefault();
    }
  }

  protected onHide(): void {
    if (document.visibilityState === 'hidden' && this.store.state() === 'pending') {
      void this.store.flush();
    }
  }

  private sections(): ResumeSection[] {
    return this.store.resume()!.content.sections;
  }
}

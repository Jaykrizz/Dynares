import { HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, OnDestroy, signal } from '@angular/core';
import { errorCode, errorMessages } from '../../core/api';
import { AuthService } from '../../core/auth.service';
import { ResumeContent, ResumeDetail } from '../resumes/resume.model';
import { ResumeService } from '../resumes/resume.service';
import { ResumeIssue, validateResume } from '../resumes/resume.validation';
import { buildDocument, ResumeDocument } from '../templates/resume-document';

export type SaveState = 'saved' | 'pending' | 'saving' | 'invalid' | 'error' | 'conflict';

export interface ResumeDraft {
  title: string;
  templateKey?: string;
  content: ResumeContent;
  baseVersion: number;
  savedAt: string;
}

export const AUTOSAVE_DELAY = 1000;
const RETRY_DELAYS = [2000, 5000, 10000, 30000];

const clone = <T>(value: T): T => JSON.parse(JSON.stringify(value)) as T;

/** Holds the resume being edited and saves changes automatically. */
@Injectable()
export class ResumeEditorStore implements OnDestroy {
  private readonly api = inject(ResumeService);
  private readonly auth = inject(AuthService);

  readonly resume = signal<ResumeDetail | null>(null);
  readonly state = signal<SaveState>('saved');
  readonly issues = signal<ResumeIssue[]>([]);
  readonly saveErrors = signal<string[]>([]);
  readonly lastSavedAt = signal<Date | null>(null);
  readonly recoverable = signal<ResumeDraft | null>(null);
  readonly retrying = signal(false);
  readonly dirty = computed(() => this.state() !== 'saved');
  private readonly changes = signal(0);
  readonly document = computed<ResumeDocument | null>(() => {
    this.changes();
    const resume = this.resume();
    return resume ? buildDocument(resume.content, resume.templateKey) : null;
  });

  private version = 0;
  private revision = 0;
  private savedRevision = 0;
  private timer: ReturnType<typeof setTimeout> | undefined;
  private inFlight: Promise<void> | null = null;
  private retries = 0;
  private destroyed = false;
  private key: string | null = null;

  async load(id: string): Promise<void> {
    const userId = this.auth.user()?.id;
    const resume = await this.api.get(id);
    this.key = userId ? `dynares.draft.${userId}.${id}` : null;
    this.apply(resume);
    const draft = this.readDraft();
    if (draft) {
      if (
        draft.title === resume.title &&
        (draft.templateKey ?? resume.templateKey) === resume.templateKey &&
        JSON.stringify(draft.content) === JSON.stringify(resume.content)
      ) {
        this.clearDraft();
      } else {
        this.recoverable.set(draft);
      }
    }
  }

  /** Call after changing the resume object in place. */
  changed(): void {
    if (!this.resume() || this.recoverable()) {
      return;
    }
    this.revision++;
    this.changes.update((n) => n + 1);
    this.writeDraft();
    const issues = this.validate();
    if (this.state() === 'conflict') {
      return;
    }
    if (issues.length) {
      this.cancelTimer();
      this.state.set('invalid');
      return;
    }
    if (this.state() !== 'saving') {
      this.state.set('pending');
    }
    this.retries = 0;
    this.schedule(AUTOSAVE_DELAY);
  }

  /** Saves any pending changes now. Resolves true when everything is saved. */
  async flush(): Promise<boolean> {
    this.cancelTimer();
    if (this.inFlight) {
      await this.inFlight;
    }
    if (this.revision !== this.savedRevision && this.state() !== 'conflict') {
      this.cancelTimer();
      await this.save();
    }
    return this.revision === this.savedRevision;
  }

  async retry(): Promise<void> {
    this.retries = 0;
    await this.flush();
  }

  restoreDraft(): void {
    const draft = this.recoverable();
    const resume = this.resume();
    if (!draft || !resume) {
      return;
    }
    this.recoverable.set(null);
    this.resume.set({
      ...resume,
      title: draft.title,
      templateKey: draft.templateKey ?? resume.templateKey,
      content: clone(draft.content),
    });
    if (draft.baseVersion !== this.version) {
      // The server copy moved on since this draft was made.
      this.revision++;
      this.validate();
      this.state.set('conflict');
      return;
    }
    this.changed();
  }

  discardDraft(): void {
    this.recoverable.set(null);
    this.clearDraft();
  }

  async keepMine(): Promise<void> {
    const resume = this.resume();
    if (!resume) {
      return;
    }
    try {
      const latest = await this.api.get(resume.id);
      this.version = latest.version;
    } catch (error) {
      this.saveErrors.set(errorMessages(error));
      return;
    }
    this.state.set('pending');
    this.writeDraft();
    await this.save();
  }

  async loadLatest(): Promise<void> {
    const resume = this.resume();
    if (!resume) {
      return;
    }
    try {
      this.apply(await this.api.get(resume.id));
      this.clearDraft();
    } catch (error) {
      this.saveErrors.set(errorMessages(error));
    }
  }

  ngOnDestroy(): void {
    this.destroyed = true;
    this.cancelTimer();
  }

  private apply(resume: ResumeDetail): void {
    this.cancelTimer();
    this.version = resume.version;
    this.revision = this.savedRevision = 0;
    this.retries = 0;
    this.resume.set(resume);
    this.state.set('saved');
    this.issues.set([]);
    this.saveErrors.set([]);
    this.retrying.set(false);
    this.lastSavedAt.set(new Date(resume.updatedAtUtc));
  }

  private validate(): ResumeIssue[] {
    const resume = this.resume()!;
    const issues = validateResume(resume.title, resume.content);
    this.issues.set(issues);
    return issues;
  }

  private schedule(delay: number): void {
    this.cancelTimer();
    if (!this.destroyed) {
      this.timer = setTimeout(() => void this.save(), delay);
    }
  }

  private cancelTimer(): void {
    clearTimeout(this.timer);
    this.timer = undefined;
  }

  private save(): Promise<void> {
    if (this.inFlight) {
      return this.inFlight;
    }
    const resume = this.resume();
    if (!resume || this.revision === this.savedRevision) {
      return Promise.resolve();
    }
    if (this.validate().length) {
      this.state.set('invalid');
      return Promise.resolve();
    }
    this.inFlight = this.send(resume).finally(() => {
      this.inFlight = null;
    });
    return this.inFlight;
  }

  private async send(resume: ResumeDetail): Promise<void> {
    const revision = this.revision;
    this.state.set('saving');
    this.retrying.set(false);
    try {
      const saved = await this.api.update(resume.id, {
        title: resume.title.trim(),
        templateKey: resume.templateKey,
        content: clone(resume.content),
        version: this.version,
      });
      this.version = saved.version;
      this.savedRevision = revision;
      this.retries = 0;
      this.saveErrors.set([]);
      this.lastSavedAt.set(new Date(saved.updatedAtUtc));
      if (this.revision === revision) {
        this.clearDraft();
        this.state.set('saved');
      } else {
        this.writeDraft();
        if (this.issues().length) {
          this.state.set('invalid');
        } else {
          this.state.set('pending');
          this.schedule(AUTOSAVE_DELAY);
        }
      }
    } catch (error) {
      this.handleFailure(error);
    }
  }

  private handleFailure(error: unknown): void {
    this.cancelTimer();
    const status = error instanceof HttpErrorResponse ? error.status : 0;
    this.saveErrors.set(errorMessages(error));
    if (errorCode(error) === 'VersionConflict') {
      this.state.set('conflict');
      return;
    }
    this.state.set('error');
    const transient = status === 0 || status === 408 || status === 429 || status >= 500;
    if (transient && this.retries < RETRY_DELAYS.length && !this.destroyed) {
      this.retrying.set(true);
      this.schedule(RETRY_DELAYS[this.retries++]);
    }
  }

  private draftKey(): string | null {
    return this.key;
  }

  private writeDraft(): void {
    const key = this.draftKey();
    const resume = this.resume();
    if (!key || !resume) {
      return;
    }
    const draft: ResumeDraft = {
      title: resume.title,
      templateKey: resume.templateKey,
      content: resume.content,
      baseVersion: this.version,
      savedAt: new Date().toISOString(),
    };
    try {
      localStorage.setItem(key, JSON.stringify(draft));
    } catch {
      // Storage may be full or blocked; the in-memory copy is still there.
    }
  }

  private readDraft(): ResumeDraft | null {
    const key = this.draftKey();
    try {
      const raw = key ? localStorage.getItem(key) : null;
      const draft = raw ? (JSON.parse(raw) as ResumeDraft) : null;
      return draft?.content?.sections ? draft : null;
    } catch {
      return null;
    }
  }

  private clearDraft(): void {
    const key = this.draftKey();
    if (key) {
      localStorage.removeItem(key);
    }
  }
}

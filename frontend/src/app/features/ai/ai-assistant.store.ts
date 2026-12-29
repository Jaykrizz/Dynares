import { inject, Injectable, OnDestroy, signal } from '@angular/core';
import { ResumeEditorStore } from '../editor/resume-editor.store';
import { AiKeysService } from './ai-keys.service';
import { AiError } from './providers';
import {
  AiResult,
  AiTaskKind,
  applySuggestion,
  buildJob,
  parseResult,
  Suggestion,
} from './ai-tasks';

/** Keeps AI suggestions while the editor is open. Nothing changes until the user applies it. */
@Injectable()
export class AiAssistantStore implements OnDestroy {
  private readonly keys = inject(AiKeysService);
  private readonly editor = inject(ResumeEditorStore);
  private controller: AbortController | null = null;

  readonly kind = signal<AiTaskKind>('summary');
  readonly entry = signal('');
  readonly jobPost = signal('');
  readonly busy = signal(false);
  readonly error = signal('');
  readonly result = signal<AiResult | null>(null);

  choose(kind: AiTaskKind): void {
    if (this.busy()) {
      return;
    }
    this.kind.set(kind);
    this.error.set('');
    this.result.set(null);
  }

  async run(): Promise<void> {
    const resume = this.editor.resume();
    if (!resume || this.busy()) {
      return;
    }
    this.error.set('');
    this.result.set(null);
    this.busy.set(true);
    this.controller = new AbortController();
    try {
      const job = buildJob(this.kind(), resume.content, {
        entry: this.entry(),
        jobPost: this.jobPost(),
      });
      const raw = await this.keys.complete(job.request, this.controller.signal);
      this.result.set(parseResult(job, raw));
    } catch (e) {
      this.error.set(e instanceof AiError ? e.message : 'Something went wrong. Please try again.');
    } finally {
      this.controller = null;
      this.busy.set(false);
    }
  }

  cancel(): void {
    this.controller?.abort();
  }

  apply(suggestion: Suggestion): void {
    const resume = this.editor.resume();
    if (!resume || suggestion.status !== 'pending') {
      return;
    }
    const problem = applySuggestion(resume.content, suggestion);
    this.error.set(problem ?? '');
    if (!problem) {
      this.editor.changed();
    }
    this.touch();
  }

  applyAll(): void {
    for (const s of this.result()?.suggestions ?? []) {
      if (s.status === 'pending') {
        this.apply(s);
        if (this.error()) {
          return;
        }
      }
    }
  }

  dismiss(suggestion: Suggestion): void {
    suggestion.status = 'dismissed';
    this.touch();
  }

  clear(): void {
    this.result.set(null);
    this.error.set('');
  }

  private touch(): void {
    this.result.update((r) => (r ? { ...r } : r));
  }

  ngOnDestroy(): void {
    this.cancel();
  }
}

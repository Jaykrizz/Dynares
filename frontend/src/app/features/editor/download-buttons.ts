import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, output, signal } from '@angular/core';
import { ExportFormat, ResumeService } from '../resumes/resume.service';
import { ResumeEditorStore } from './resume-editor.store';

@Component({
  selector: 'app-download-buttons',
  standalone: true,
  template: `
    <div class="downloads" role="group" aria-label="Download resume">
      @for (format of formats; track format) {
        <button
          class="btn btn-sm"
          [class.btn-primary]="format === 'pdf'"
          type="button"
          [attr.data-format]="format"
          [disabled]="!!busy() || !!store.recoverable()"
          (click)="download(format)"
        >
          {{ busy() === format ? 'Preparing…' : 'Download ' + format.toUpperCase() }}
        </button>
      }
    </div>
  `,
  styles: `
    .downloads {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
    }
  `,
})
export class DownloadButtons {
  protected readonly store = inject(ResumeEditorStore);
  private readonly api = inject(ResumeService);

  readonly failed = output<string | null>();
  protected readonly formats: ExportFormat[] = ['pdf', 'docx'];
  protected readonly busy = signal<ExportFormat | null>(null);

  async download(format: ExportFormat): Promise<void> {
    const resume = this.store.resume();
    if (!resume || this.busy()) {
      return;
    }
    this.busy.set(format);
    this.failed.emit(null);
    try {
      if (!(await this.store.flush())) {
        this.failed.emit('Save your latest changes before downloading.');
        return;
      }
      const file = await this.api.export(resume.id, format);
      const url = URL.createObjectURL(file.blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = file.fileName;
      document.body.append(link);
      link.click();
      link.remove();
      setTimeout(() => URL.revokeObjectURL(url), 30_000);
    } catch (error) {
      const status = error instanceof HttpErrorResponse ? error.status : 0;
      this.failed.emit(
        status === 404
          ? 'This resume could not be found.'
          : status === 429
            ? 'Too many downloads at once. Please wait a minute and try again.'
            : `The ${format.toUpperCase()} file could not be downloaded. Please try again.`,
      );
    } finally {
      this.busy.set(null);
    }
  }
}

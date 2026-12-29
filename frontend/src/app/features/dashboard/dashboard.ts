import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { errorCode } from '../../core/api';
import { AuthService } from '../../core/auth.service';
import { FormErrors, FormState } from '../../shared/form-state';
import { LIMITS, PagedResult, ResumeSummary } from '../resumes/resume.model';
import { ResumeService } from '../resumes/resume.service';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [RouterLink, FormsModule, DatePipe, FormErrors],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class Dashboard {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ResumeService);
  private readonly router = inject(Router);

  protected readonly state = new FormState();
  protected readonly action = new FormState();
  protected readonly page = signal<PagedResult<ResumeSummary> | null>(null);
  protected readonly creating = signal(false);
  protected readonly renaming = signal<string | null>(null);
  protected readonly deleting = signal<string | null>(null);
  protected readonly maxTitle = LIMITS.title;

  protected search = '';
  protected newTitle = '';
  protected renameTitle = '';
  private searchTimer: ReturnType<typeof setTimeout> | undefined;
  private loadId = 0;

  constructor() {
    void this.load(1);
  }

  protected async load(page: number): Promise<void> {
    const id = ++this.loadId;
    const loader = new FormState();
    this.state.errors.set([]);
    await loader.run(async () => {
      let result = await this.api.list(page, 12, this.search);
      if (!result.items.length && page > 1) {
        result = await this.api.list(Math.max(1, result.totalPages), 12, this.search);
      }
      if (id === this.loadId) {
        this.page.set(result);
      }
    });
    if (id === this.loadId) {
      this.state.errors.set(loader.errors());
    }
  }

  protected onSearch(): void {
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => void this.load(1), 300);
  }

  protected startCreate(): void {
    this.newTitle = '';
    this.action.errors.set([]);
    this.creating.set(true);
    setTimeout(() => document.getElementById('new-title')?.focus());
  }

  protected async create(): Promise<void> {
    const title = this.newTitle.trim();
    if (!title) {
      this.action.errors.set(['Enter a title for your resume.']);
      return;
    }
    await this.action.run(async () => {
      const resume = await this.api.create(title);
      await this.router.navigate(['/resumes', resume.id]);
    });
  }

  protected async duplicate(resume: ResumeSummary): Promise<void> {
    await this.act(() => this.api.duplicate(resume.id), 1);
  }

  protected startRename(resume: ResumeSummary): void {
    this.deleting.set(null);
    this.renameTitle = resume.title;
    this.renaming.set(resume.id);
  }

  protected async rename(resume: ResumeSummary): Promise<void> {
    const title = this.renameTitle.trim();
    if (!title) {
      this.action.errors.set(['Enter a title for your resume.']);
      return;
    }
    await this.act(() => this.api.rename(resume.id, title, resume.version));
    this.renaming.set(null);
  }

  protected startDelete(resume: ResumeSummary): void {
    this.renaming.set(null);
    this.deleting.set(resume.id);
  }

  protected async remove(resume: ResumeSummary): Promise<void> {
    await this.act(async () => {
      await this.api.delete(resume.id, resume.version);
      localStorage.removeItem(`dynares.draft.${this.auth.user()?.id}.${resume.id}`);
    });
    this.deleting.set(null);
  }

  private async act(task: () => Promise<unknown>, page = this.page()?.page ?? 1): Promise<void> {
    let conflict = false;
    await this.action.run(task, (error) => {
      conflict = errorCode(error) === 'VersionConflict';
    });
    if (!this.action.errors().length || conflict) {
      await this.load(page);
    }
  }
}

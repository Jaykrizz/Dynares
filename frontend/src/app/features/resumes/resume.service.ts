import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { apiUrl } from '../../core/api';
import { PagedResult, ResumeContent, ResumeDetail, ResumeSummary } from './resume.model';

export interface ResumeUpdate {
  title: string;
  templateKey: string;
  content: ResumeContent;
  version: number;
}

@Injectable({ providedIn: 'root' })
export class ResumeService {
  private readonly http = inject(HttpClient);

  list(page = 1, pageSize = 12, search = ''): Promise<PagedResult<ResumeSummary>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (search.trim()) {
      params = params.set('search', search.trim());
    }
    return firstValueFrom(
      this.http.get<PagedResult<ResumeSummary>>(apiUrl('/resumes'), { params }),
    );
  }

  get(id: string): Promise<ResumeDetail> {
    return firstValueFrom(this.http.get<ResumeDetail>(apiUrl(`/resumes/${id}`)));
  }

  create(title: string): Promise<ResumeDetail> {
    return firstValueFrom(this.http.post<ResumeDetail>(apiUrl('/resumes'), { title }));
  }

  update(id: string, update: ResumeUpdate): Promise<ResumeDetail> {
    return firstValueFrom(this.http.put<ResumeDetail>(apiUrl(`/resumes/${id}`), update));
  }

  rename(id: string, title: string, version: number): Promise<ResumeDetail> {
    return firstValueFrom(
      this.http.patch<ResumeDetail>(apiUrl(`/resumes/${id}/title`), { title, version }),
    );
  }

  duplicate(id: string): Promise<ResumeDetail> {
    return firstValueFrom(this.http.post<ResumeDetail>(apiUrl(`/resumes/${id}/duplicate`), {}));
  }

  async delete(id: string, version: number): Promise<void> {
    await firstValueFrom(this.http.delete(apiUrl(`/resumes/${id}`), { params: { version } }));
  }
}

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

export type ExportFormat = 'pdf' | 'docx';

export interface ExportedFile {
  blob: Blob;
  fileName: string;
}

export function fileNameFrom(header: string | null): string | null {
  if (!header) {
    return null;
  }
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(header);
  if (encoded) {
    try {
      return decodeURIComponent(encoded[1].trim());
    } catch {
      // Fall through to the plain name.
    }
  }
  const plain = /filename="?([^";]+)"?/i.exec(header);
  return plain ? plain[1].trim() : null;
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

  async export(id: string, format: ExportFormat): Promise<ExportedFile> {
    const response = await firstValueFrom(
      this.http.get(apiUrl(`/resumes/${id}/export/${format}`), {
        observe: 'response',
        responseType: 'blob',
      }),
    );
    return {
      blob: response.body!,
      fileName: fileNameFrom(response.headers.get('Content-Disposition')) ?? `resume.${format}`,
    };
  }

  async delete(id: string, version: number): Promise<void> {
    await firstValueFrom(this.http.delete(apiUrl(`/resumes/${id}`), { params: { version } }));
  }
}

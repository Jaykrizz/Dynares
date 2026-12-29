import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { apiUrl } from '../../core/api';
import { fileNameFrom, ResumeService } from '../resumes/resume.service';
import { DownloadButtons } from './download-buttons';
import { ResumeEditorStore } from './resume-editor.store';

describe('DownloadButtons', () => {
  let fixture: ComponentFixture<DownloadButtons>;
  let calls: string[];
  let saved: boolean;
  let failure: unknown;
  let errors: (string | null)[];
  let clicked: string[];

  beforeEach(() => {
    calls = [];
    saved = true;
    failure = null;
    errors = [];
    clicked = [];
    URL.createObjectURL = () => 'blob:test';
    URL.revokeObjectURL = () => undefined;
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      clicked.push(this.download);
    });
    TestBed.configureTestingModule({
      providers: [
        {
          provide: ResumeEditorStore,
          useValue: {
            resume: signal({ id: 'r1' }),
            recoverable: signal(null),
            flush: async () => {
              calls.push('flush');
              return saved;
            },
          },
        },
        {
          provide: ResumeService,
          useValue: {
            export: async (id: string, format: string) => {
              calls.push(`${id}/${format}`);
              if (failure) {
                throw failure;
              }
              return { blob: new Blob(['x']), fileName: `My-resume.${format}` };
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(DownloadButtons);
    fixture.componentInstance.failed.subscribe((e) => errors.push(e));
    fixture.detectChanges();
  });

  afterEach(() => vi.restoreAllMocks());

  it('saves first and allows repeated downloads', async () => {
    const buttons = fixture.componentInstance;
    await buttons.download('pdf');
    await buttons.download('docx');
    await buttons.download('pdf');
    expect(calls).toEqual(['flush', 'r1/pdf', 'flush', 'r1/docx', 'flush', 'r1/pdf']);
    expect(clicked).toEqual(['My-resume.pdf', 'My-resume.docx', 'My-resume.pdf']);
  });

  it('does not download when changes cannot be saved', async () => {
    saved = false;
    await fixture.componentInstance.download('pdf');
    expect(calls).toEqual(['flush']);
    expect(errors.at(-1)).toContain('Save your latest changes');
  });

  it('reports a failed download and lets the user retry', async () => {
    failure = new HttpErrorResponse({ status: 500 });
    await fixture.componentInstance.download('docx');
    expect(errors.at(-1)).toContain('DOCX');
    fixture.detectChanges();
    const button: HTMLButtonElement = fixture.nativeElement.querySelector('[data-format=docx]');
    expect(button.disabled).toBe(false);
  });
});

describe('ResumeService.export', () => {
  it('reads the file and its name', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const result = TestBed.inject(ResumeService).export('r1', 'pdf');
    const request = TestBed.inject(HttpTestingController).expectOne(
      apiUrl('/resumes/r1/export/pdf'),
    );
    expect(request.request.responseType).toBe('blob');
    request.flush(new Blob(['%PDF']), {
      headers: {
        'Content-Disposition': "attachment; filename=My-resume.pdf; filename*=UTF-8''My-resume.pdf",
      },
    });
    expect((await result).fileName).toBe('My-resume.pdf');
  });

  it('parses file names', () => {
    expect(
      fileNameFrom("attachment; filename=Zo_-CV.docx; filename*=UTF-8''Zo%C3%AB-CV.docx"),
    ).toBe('Zoë-CV.docx');
    expect(fileNameFrom('attachment; filename="a.pdf"')).toBe('a.pdf');
    expect(fileNameFrom(null)).toBeNull();
  });
});

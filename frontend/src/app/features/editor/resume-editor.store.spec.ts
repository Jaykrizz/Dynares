import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../core/auth.service';
import { ResumeDetail } from '../resumes/resume.model';
import { ResumeService, ResumeUpdate } from '../resumes/resume.service';
import { AUTOSAVE_DELAY, ResumeEditorStore } from './resume-editor.store';

const sample = (): ResumeDetail => ({
  id: 'r1',
  title: 'My resume',
  templateKey: 'classic',
  version: 1,
  createdAtUtc: '2026-01-01T00:00:00Z',
  updatedAtUtc: '2026-01-01T00:00:00Z',
  content: {
    schemaVersion: 1,
    contact: {
      fullName: '',
      headline: '',
      email: '',
      phone: '',
      location: '',
      links: [],
      customFields: [],
    },
    sections: [
      {
        id: 'summary',
        type: 'summary',
        title: 'Summary',
        visible: true,
        text: '',
        entries: [],
        customFields: [],
      },
    ],
  },
});

describe('ResumeEditorStore', () => {
  let server: ResumeDetail;
  let updates: ResumeUpdate[];
  let failure: HttpErrorResponse | null;
  let store: ResumeEditorStore;

  beforeEach(async () => {
    vi.useFakeTimers();
    localStorage.clear();
    server = sample();
    updates = [];
    failure = null;
    const api = {
      get: async () => structuredClone(server),
      update: async (_id: string, update: ResumeUpdate) => {
        updates.push(update);
        if (failure) {
          throw failure;
        }
        server = { ...server, ...structuredClone(update), version: server.version + 1 };
        return structuredClone(server);
      },
    };
    TestBed.configureTestingModule({
      providers: [
        ResumeEditorStore,
        { provide: ResumeService, useValue: api },
        { provide: AuthService, useValue: { user: signal({ id: 'u1' }) } },
      ],
    });
    store = TestBed.inject(ResumeEditorStore);
    await store.load('r1');
  });

  afterEach(() => {
    store.ngOnDestroy();
    vi.useRealTimers();
  });

  function edit(name: string) {
    store.resume()!.content.contact.fullName = name;
    store.changed();
  }

  it('autosaves after a pause', async () => {
    edit('A');
    edit('Ada');
    expect(store.state()).toBe('pending');
    await vi.advanceTimersByTimeAsync(AUTOSAVE_DELAY);
    expect(updates.length).toBe(1);
    expect(server.content.contact.fullName).toBe('Ada');
    expect(store.state()).toBe('saved');
    expect(localStorage.length).toBe(0);
  });

  it('holds back invalid changes', async () => {
    store.resume()!.title = ' ';
    store.changed();
    await vi.advanceTimersByTimeAsync(AUTOSAVE_DELAY * 2);
    expect(store.state()).toBe('invalid');
    expect(updates.length).toBe(0);
  });

  it('keeps a draft and retries after a failed save', async () => {
    failure = new HttpErrorResponse({ status: 0 });
    edit('Ada');
    await vi.advanceTimersByTimeAsync(AUTOSAVE_DELAY);
    expect(store.state()).toBe('error');
    expect(localStorage.getItem('dynares.draft.u1.r1')).toContain('Ada');

    failure = null;
    await vi.advanceTimersByTimeAsync(2000);
    expect(store.state()).toBe('saved');
    expect(server.content.contact.fullName).toBe('Ada');
  });

  it('offers to restore an unsaved draft', async () => {
    failure = new HttpErrorResponse({ status: 503 });
    edit('Ada');
    await vi.advanceTimersByTimeAsync(AUTOSAVE_DELAY);
    store.ngOnDestroy();
    failure = null;

    const reopened = TestBed.runInInjectionContext(() => new ResumeEditorStore());
    await reopened.load('r1');
    expect(reopened.recoverable()?.content.contact.fullName).toBe('Ada');
    reopened.restoreDraft();
    expect(await reopened.flush()).toBe(true);
    expect(server.content.contact.fullName).toBe('Ada');
  });

  it('lets the user resolve a conflict', async () => {
    failure = new HttpErrorResponse({ status: 409, error: { code: 'VersionConflict' } });
    edit('Ada');
    await vi.advanceTimersByTimeAsync(AUTOSAVE_DELAY);
    expect(store.state()).toBe('conflict');

    failure = null;
    server.version = 5;
    await store.keepMine();
    expect(updates.at(-1)?.version).toBe(5);
    expect(store.state()).toBe('saved');
  });
});

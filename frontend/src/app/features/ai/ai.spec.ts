import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { aiKeyStorageName, clearSessionAiKeys } from '../../core/ai-key-storage';
import { AuthService } from '../../core/auth.service';
import { ResumeEditorStore } from '../editor/resume-editor.store';
import { newEntry, ResumeContent } from '../resumes/resume.model';
import { AiAssistantStore } from './ai-assistant.store';
import { AiKeysService } from './ai-keys.service';
import { AiSettings } from './ai-settings';
import { applySuggestion, buildJob, parseResult } from './ai-tasks';
import { findProvider, ProviderId, PROVIDERS } from './providers';

const KEY = 'test-key-1234';

afterEach(() => {
  localStorage.clear();
  sessionStorage.clear();
});

const content = (): ResumeContent => ({
  schemaVersion: 1,
  contact: {
    fullName: 'Alex Morgan',
    headline: 'Engineer',
    email: 'alex@example.com',
    phone: '555-0100',
    location: 'Austin',
    links: [],
    customFields: [],
  },
  sections: [
    {
      id: 'summary',
      type: 'summary',
      title: 'Summary',
      visible: true,
      text: 'I am engineer.',
      entries: [],
      customFields: [],
    },
    {
      id: 'experience',
      type: 'experience',
      title: 'Experience',
      visible: true,
      text: '',
      customFields: [],
      entries: [
        {
          ...newEntry(),
          id: 'e1',
          title: 'Lead',
          subtitle: 'Northwind',
          description: 'Led team.',
          bullets: ['Did work', 'Helped'],
        },
      ],
    },
    {
      id: 'hidden',
      type: 'custom',
      title: 'Hidden',
      visible: false,
      text: 'Secret',
      entries: [],
      customFields: [],
    },
  ],
});

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const answer = (id: ProviderId, value: unknown) => {
  const text = JSON.stringify(value);
  return id === 'gemini'
    ? json({
        candidates: [{ content: { parts: [{ text: 'thinking', thought: true }, { text }] } }],
      })
    : json({ choices: [{ message: { content: text } }] });
};

describe('AI providers', () => {
  let fetchMock: ReturnType<typeof vi.fn>;
  beforeEach(() => {
    fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
  });
  afterEach(() => vi.unstubAllGlobals());

  for (const provider of PROVIDERS) {
    it(`${provider.name} sends the key only to the provider, in a header`, async () => {
      fetchMock.mockResolvedValueOnce(answer(provider.id, { ok: true }));
      const text = await provider.complete(KEY, provider.defaultModel, {
        system: 'sys',
        prompt: 'hello',
      });
      expect(JSON.parse(text)).toEqual({ ok: true });
      const [url, init] = fetchMock.mock.calls[0];
      expect(new URL(url).origin).toBe(provider.origin);
      expect(url).not.toContain(KEY);
      expect(init.body).not.toContain(KEY);
      expect(Object.values(init.headers).join()).toContain(KEY);
      expect(init.credentials).toBe('omit');
      expect(init.referrerPolicy).toBe('no-referrer');
      expect(init.body).toContain('hello');
    });
  }

  it('lists usable models when testing a key', async () => {
    fetchMock.mockResolvedValueOnce(
      json({
        models: [
          { name: 'models/gemini-helium', supportedGenerationMethods: ['generateContent'] },
          { name: 'models/gemini-embedding', supportedGenerationMethods: ['embedContent'] },
        ],
      }),
    );
    expect(await findProvider('gemini')!.test(KEY)).toEqual(['gemini-helium']);
    fetchMock.mockResolvedValueOnce(json({ data: [{ id: 'gpt-6.2-sol' }, { id: 'whisper-1' }] }));
    expect(await findProvider('openai')!.test(KEY)).toEqual(['gpt-6.2-sol']);
    fetchMock.mockResolvedValueOnce(
      json({ data: [{ id: 'openai/gpt-oss-120b' }, { id: 'whisper-large-v3' }] }),
    );
    expect(await findProvider('groq')!.test(KEY)).toEqual(['openai/gpt-oss-120b']);
  });

  it('explains failures without repeating the key', async () => {
    const openai = findProvider('openai')!;
    fetchMock.mockResolvedValueOnce(
      json({ error: { message: `Incorrect API key provided: ${KEY}` } }, 401),
    );
    await expect(openai.test(KEY)).rejects.toThrow('OpenAI did not accept this API key.');
    fetchMock.mockResolvedValueOnce(json({}, 429));
    await expect(openai.test(KEY)).rejects.toThrow('limit');
    fetchMock.mockRejectedValueOnce(new TypeError('Failed to fetch'));
    await expect(openai.test(KEY)).rejects.toThrow('Could not reach OpenAI');
    fetchMock.mockResolvedValueOnce(json({ choices: [] }));
    await expect(openai.complete(KEY, 'm', { system: '', prompt: '' })).rejects.toThrow('empty');
  });
});

describe('AI keys', () => {
  let user: ReturnType<typeof signal<{ id: string } | null>>;
  let keys: AiKeysService;
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    user = signal<{ id: string } | null>({ id: 'u1' });
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { user } },
      ],
    });
    keys = TestBed.inject(AiKeysService);
  });
  afterEach(() => vi.unstubAllGlobals());

  it('keeps keys in session storage by default', () => {
    keys.save('openai', KEY);
    expect(sessionStorage.getItem(aiKeyStorageName('u1'))).toContain(KEY);
    expect(localStorage.length).toBe(0);
    expect(keys.hint('openai')).toBe('••••1234');
  });

  it('selects, switches, and removes keys', () => {
    keys.save('openai', KEY);
    keys.save('groq', 'gsk-2');
    expect(keys.active()?.id).toBe('openai');
    keys.select('groq');
    expect(keys.active()?.id).toBe('groq');
    keys.remove('groq');
    expect(keys.active()?.id).toBe('openai');
    keys.remove('openai');
    expect(keys.active()).toBeNull();
    expect(sessionStorage.length).toBe(0);
  });

  it('keeps each user separate', () => {
    keys.save('openai', KEY);
    user.set({ id: 'u2' });
    expect(keys.active()).toBeNull();
    user.set({ id: 'u1' });
    expect(keys.active()?.id).toBe('openai');
    clearSessionAiKeys();
    expect(sessionStorage.length).toBe(0);
  });

  it('asks before keeping keys on the device', () => {
    keys.save('openai', KEY);
    const fixture = TestBed.createComponent(AiSettings);
    fixture.detectChanges();
    const click = (label: string) => {
      const button = [...fixture.nativeElement.querySelectorAll('button')].find((b: any) =>
        b.textContent.includes(label),
      );
      button.click();
      fixture.detectChanges();
    };
    click('Remember keys');
    expect(localStorage.length).toBe(0);
    expect(fixture.nativeElement.textContent).toContain('not a secure vault');
    click('I understand');
    expect(localStorage.getItem(aiKeyStorageName('u1'))).toContain(KEY);
    expect(sessionStorage.length).toBe(0);
    click('this tab only');
    expect(localStorage.length).toBe(0);
  });

  it('never sends keys through the app HTTP client', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json({ data: [] })));
    keys.save('openai', KEY);
    await keys.test('openai');
    TestBed.inject(HttpTestingController).verify();
  });
});

describe('AI tasks', () => {
  it('leaves contact details and hidden sections out of prompts', () => {
    const { prompt } = buildJob('summary', content()).request;
    expect(prompt).toContain('Northwind');
    for (const secret of ['alex@example.com', '555-0100', 'Austin', 'Secret']) {
      expect(prompt).not.toContain(secret);
    }
  });

  it('targets the right text for each task', () => {
    const c = content();
    expect(buildJob('summary', c).targets.map((t) => t.field)).toEqual(['text']);
    expect(buildJob('bullets', c, { entry: 'experience/e1' }).targets.map((t) => t.value)).toEqual([
      'Did work',
      'Helped',
    ]);
    expect(buildJob('grammar', c).targets).toHaveLength(4);
    expect(buildJob('tailor', c, { jobPost: 'Angular role' }).request.prompt).toContain(
      'Angular role',
    );
    expect(() => buildJob('cover', c)).toThrow('job post');
  });

  it('reads fenced JSON and ignores unknown or unchanged items', () => {
    const job = buildJob('grammar', content());
    const raw =
      '```json\n' +
      JSON.stringify({
        changes: [
          { ref: 't1', text: 'I am an engineer.', reason: 'Article' },
          { ref: 't2', text: 'Led team.' },
          { ref: 'nope', text: 'x' },
        ],
      }) +
      '\n```';
    expect(parseResult(job, raw).suggestions.map((s) => s.text)).toEqual(['I am an engineer.']);
    expect(() => parseResult(job, 'sorry')).toThrow('format');
  });

  it('will not overwrite text edited in the meantime', () => {
    const c = content();
    const job = buildJob('summary', c);
    const [s] = parseResult(
      job,
      JSON.stringify({ changes: [{ ref: 't1', text: 'New' }] }),
    ).suggestions;
    c.sections[0].text = 'Edited';
    expect(applySuggestion(c, s)).toContain('changed');
    expect(c.sections[0].text).toBe('Edited');
  });
});

describe('AiAssistantStore', () => {
  let resume: { content: ResumeContent };
  let changed: ReturnType<typeof vi.fn>;
  let store: AiAssistantStore;
  let fetchMock: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    resume = { content: content() };
    changed = vi.fn();
    fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
    TestBed.configureTestingModule({
      providers: [
        AiAssistantStore,
        { provide: AuthService, useValue: { user: signal({ id: 'u1' }) } },
        { provide: ResumeEditorStore, useValue: { resume: signal(resume), changed } },
      ],
    });
    TestBed.inject(AiKeysService).save('groq', KEY);
    store = TestBed.inject(AiAssistantStore);
  });
  afterEach(() => vi.unstubAllGlobals());

  it('applies suggestions only when asked', async () => {
    store.choose('bullets');
    store.entry.set('experience/e1');
    fetchMock.mockResolvedValueOnce(
      answer('groq', {
        changes: [
          { ref: 't3', text: 'Delivered work' },
          { ref: 't4', text: 'Supported peers' },
        ],
      }),
    );
    await store.run();
    const bullets = resume.content.sections[1].entries[0].bullets;
    expect(bullets).toEqual(['Did work', 'Helped']);
    const [first, second] = store.result()!.suggestions;
    store.apply(first);
    store.dismiss(second);
    expect(bullets).toEqual(['Delivered work', 'Helped']);
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it('drafts a cover letter without touching the resume', async () => {
    store.choose('cover');
    store.jobPost.set('Engineer role');
    fetchMock.mockResolvedValueOnce(answer('groq', { letter: 'Dear team' }));
    await store.run();
    expect(store.result()!.letter).toBe('Dear team');
    expect(changed).not.toHaveBeenCalled();
  });

  it('shows provider errors', async () => {
    fetchMock.mockResolvedValueOnce(json({}, 401));
    await store.run();
    expect(store.error()).toContain('did not accept');
    expect(store.busy()).toBe(false);
  });
});

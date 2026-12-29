export type ProviderId = 'gemini' | 'openai' | 'groq';

export interface AiRequest {
  system: string;
  prompt: string;
}

export interface AiProvider {
  id: ProviderId;
  name: string;
  origin: string;
  defaultModel: string;
  keyUrl: string;
  /** False when the provider cannot be called straight from a browser. */
  browserSupported: boolean;
  browserNote: string;
  test(key: string, signal?: AbortSignal): Promise<string[]>;
  complete(key: string, model: string, request: AiRequest, signal?: AbortSignal): Promise<string>;
}

export class AiError extends Error {}

const TIMEOUT_MS = 90_000;

/** Calls a provider directly. It bypasses the app's HTTP client so keys and app tokens never mix. */
async function send(
  provider: Pick<AiProvider, 'name' | 'origin' | 'browserSupported'>,
  path: string,
  headers: Record<string, string>,
  body?: unknown,
  signal?: AbortSignal,
): Promise<any> {
  if (!provider.browserSupported) {
    throw new AiError(`${provider.name} cannot be used from the browser.`);
  }
  const controller = new AbortController();
  let timedOut = false;
  const timer = setTimeout(() => {
    timedOut = true;
    controller.abort();
  }, TIMEOUT_MS);
  const cancel = () => controller.abort();
  signal?.addEventListener('abort', cancel);
  if (signal?.aborted) {
    cancel();
  }

  let response: Response;
  let data: any;
  try {
    response = await fetch(provider.origin + path, {
      method: body === undefined ? 'GET' : 'POST',
      headers: body === undefined ? headers : { ...headers, 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
      mode: 'cors',
      credentials: 'omit',
      cache: 'no-store',
      redirect: 'error',
      referrerPolicy: 'no-referrer',
      signal: controller.signal,
    });
    data = await response.json().catch(() => null);
  } catch {
    if (signal?.aborted) {
      throw new AiError('The request was cancelled.');
    }
    if (timedOut) {
      throw new AiError(`${provider.name} took too long to answer. Please try again.`);
    }
    throw new AiError(
      `Could not reach ${provider.name}. Check your connection. If it keeps failing, ${provider.name} may be blocking browser requests.`,
    );
  } finally {
    clearTimeout(timer);
    signal?.removeEventListener('abort', cancel);
  }

  if (!response.ok) {
    const detail = String(data?.error?.message ?? '');
    if (response.status === 401 || response.status === 403 || /api key/i.test(detail)) {
      throw new AiError(`${provider.name} did not accept this API key.`);
    }
    if (response.status === 429) {
      throw new AiError(
        `${provider.name} says you have hit a rate or usage limit. Try again later.`,
      );
    }
    if (response.status === 404 || /model/i.test(detail)) {
      throw new AiError(
        `${provider.name} could not use that model. Pick another model in Settings.`,
      );
    }
    throw new AiError(`${provider.name} returned an error (${response.status}). Please try again.`);
  }
  if (!data) {
    throw new AiError(`${provider.name} sent an answer that could not be read.`);
  }
  return data;
}

function requireText(name: string, text: string | undefined | null): string {
  const value = text?.trim();
  if (!value) {
    throw new AiError(`${name} returned an empty answer. Please try again.`);
  }
  return value;
}

type ProviderInfo = Omit<AiProvider, 'test' | 'complete'>;

function chatProvider(
  info: ProviderInfo,
  base: string,
  systemRole: string,
  usable: (id: string) => boolean,
): AiProvider {
  const auth = (key: string) => ({ Authorization: `Bearer ${key}` });
  return {
    ...info,
    async test(key, signal) {
      const data = await send(info, `${base}/models`, auth(key), undefined, signal);
      return ((data.data ?? []) as { id: string }[])
        .map((m) => m.id)
        .filter(usable)
        .sort();
    },
    async complete(key, model, request, signal) {
      const data = await send(
        info,
        `${base}/chat/completions`,
        auth(key),
        {
          model,
          messages: [
            { role: systemRole, content: request.system },
            { role: 'user', content: request.prompt },
          ],
        },
        signal,
      );
      return requireText(info.name, data.choices?.[0]?.message?.content);
    },
  };
}

const geminiInfo: ProviderInfo = {
  id: 'gemini',
  name: 'Google Gemini',
  origin: 'https://generativelanguage.googleapis.com',
  defaultModel: 'gemini-helium',
  keyUrl: 'https://aistudio.google.com/apikey',
  browserSupported: true,
  browserNote:
    'Google allows browser requests. Restrict your key to the Gemini API in Google Cloud.',
};

const gemini: AiProvider = {
  ...geminiInfo,
  async test(key, signal) {
    const data = await send(
      geminiInfo,
      '/v1beta/models?pageSize=1000',
      { 'x-goog-api-key': key },
      undefined,
      signal,
    );
    return ((data.models ?? []) as { name: string; supportedGenerationMethods?: string[] }[])
      .filter((m) => m.supportedGenerationMethods?.includes('generateContent'))
      .map((m) => m.name.replace(/^models\//, ''))
      .filter((id) => id.startsWith('gemini') && !/tts|image|live|embedding|audio/.test(id))
      .sort();
  },
  async complete(key, model, request, signal) {
    const data = await send(
      geminiInfo,
      `/v1beta/models/${encodeURIComponent(model)}:generateContent`,
      { 'x-goog-api-key': key },
      {
        systemInstruction: { parts: [{ text: request.system }] },
        contents: [{ role: 'user', parts: [{ text: request.prompt }] }],
      },
      signal,
    );
    const parts = (data.candidates?.[0]?.content?.parts ?? []) as {
      text?: string;
      thought?: boolean;
    }[];
    return requireText(
      geminiInfo.name,
      parts
        .filter((p) => !p.thought)
        .map((p) => p.text ?? '')
        .join(''),
    );
  },
};

const openai = chatProvider(
  {
    id: 'openai',
    name: 'OpenAI',
    origin: 'https://api.openai.com',
    defaultModel: 'gpt-6.2-sol',
    keyUrl: 'https://platform.openai.com/api-keys',
    browserSupported: true,
    browserNote:
      'OpenAI accepts browser requests but warns that keys used in a browser can be exposed. Use a dedicated project key with a spending limit.',
  },
  '/v1',
  'developer',
  (id) =>
    /^(gpt|o\d|chat-)/.test(id) &&
    !/audio|realtime|tts|transcribe|image|search|embedding|live/.test(id),
);

const groq = chatProvider(
  {
    id: 'groq',
    name: 'Groq',
    origin: 'https://api.groq.com',
    defaultModel: 'openai/gpt-oss-120b',
    keyUrl: 'https://console.groq.com/keys',
    browserSupported: true,
    browserNote:
      'Groq accepts browser requests but warns against exposing keys in browsers. Use a key you can rotate easily.',
  },
  '/openai/v1',
  'system',
  (id) => !/whisper|guard|orpheus|tts|safeguard/.test(id),
);

export const PROVIDERS: readonly AiProvider[] = [gemini, openai, groq];

export function findProvider(id: string | null | undefined): AiProvider | undefined {
  return PROVIDERS.find((p) => p.id === id);
}

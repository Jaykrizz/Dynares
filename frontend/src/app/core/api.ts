import { HttpErrorResponse } from '@angular/common/http';
import { environment } from '../../environments/environment';

export const apiUrl = (path: string): string => `${environment.apiBaseUrl}/api${path}`;

export function errorCode(error: unknown): string | undefined {
  return error instanceof HttpErrorResponse ? error.error?.code : undefined;
}

export function errorMessages(error: unknown): string[] {
  if (errorCode(error) === 'EmailUnavailable') {
    return [(error as HttpErrorResponse).error.title];
  }
  if (!(error instanceof HttpErrorResponse) || error.status === 0 || error.status >= 500) {
    return ['Something went wrong. Please try again.'];
  }
  if (error.status === 429) {
    return ['Too many requests. Please wait a moment and try again.'];
  }
  const body = error.error;
  if (Array.isArray(body?.messages) && body.messages.length) {
    return body.messages;
  }
  if (body?.errors) {
    return Object.values(body.errors as Record<string, string[]>).flat();
  }
  return [body?.title ?? 'Something went wrong. Please try again.'];
}

import { inject, Injectable } from '@angular/core';
import { CanActivateFn, CanDeactivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  return auth.isSignedIn()
    ? true
    : inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isSignedIn() ? inject(Router).createUrlTree(['/dashboard']) : true;
};

/** Only allows redirects to paths inside this app. */
export function safeReturnUrl(url: string | null | undefined): string {
  return url && url.startsWith('/') && !url.startsWith('//') && !url.startsWith('/\\')
    ? url
    : '/dashboard';
}

export const leaveGuard: CanDeactivateFn<{ canLeave(): Promise<boolean> }> = (page) =>
  page.canLeave();

/** Lets an open page save its work before the user logs out. */
@Injectable({ providedIn: 'root' })
export class BeforeLogout {
  handler: (() => Promise<unknown>) | null = null;
}

import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

/**
 * Functional guard for routes that need a signed-in user (/quotes/:id).
 * Signed out or expired → /login?returnUrl=<where they were going>, so login can send them back.
 * Returning a UrlTree (not calling navigate) lets the router cancel this navigation and start
 * the redirect as one step. The guard runs BEFORE loadComponent, so a signed-out user never
 * downloads the detail page's chunk.
 *
 * This is for the user's experience only: the API enforces the same rule with RequireAuthorization().
 */
export const authGuard: CanActivateFn = (_route, state) => {
  if (inject(AuthService).isAuthenticated()) return true;
  return inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/**
 * Only an in-app path is a safe place to go after login. "//evil.com" and "https://…" would
 * leave the app (an open redirect), so anything else falls back to the list.
 */
export function safeReturnUrl(value: string | null | undefined): string {
  return value && value.startsWith('/') && !value.startsWith('//') && !value.startsWith('/\\') ? value : '/';
}

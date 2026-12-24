import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { ApiError } from '../http/api-error';
import { AuthService } from './auth.service';

/**
 * The API said 401 to a quotes call: the session cookie is missing or has expired.
 * Forget the user, so the navbar stops showing a dead session. It does NOT navigate: the caller decides.
 * - Add / Delete on the public list show a "sign in to …" message and stay put.
 * - The detail page (/quotes/:id) sends the user to /login and back.
 *
 * Placed first in app.config.ts, outside apiErrorInterceptor, so it sees the mapped ApiError.
 */
export const sessionExpiredInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  return next(req).pipe(
    catchError((error: unknown) => {
      if (error instanceof ApiError && error.kind === 'unauthorized') {
        auth.sessionExpired();
      }
      return throwError(() => error);
    }),
  );
};

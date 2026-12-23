import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { ApiError } from '../http/api-error';
import { AuthService } from './auth.service';

/**
 * The API said 401 to a quotes call: the token is missing, expired, or signed with an old key.
 * Forget it, so the navbar stops showing a dead session. It does NOT navigate: the caller decides.
 * - Add / Delete on the public list show a "sign in to …" message and stay put.
 * - The detail page (/quotes/:id) sends the user to /login and back.
 *
 * /api/auth/* is skipped: a 401 from POST /api/auth/login means "wrong password", which the
 * login page shows itself. Placed first in API_INTERCEPTORS, outside apiErrorInterceptor, so
 * it sees the mapped ApiError.
 */
export const sessionExpiredInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  return next(req).pipe(
    catchError((error: unknown) => {
      if (error instanceof ApiError && error.kind === 'unauthorized' && !req.url.startsWith('/api/auth/')) {
        auth.logout();
      }
      return throwError(() => error);
    }),
  );
};

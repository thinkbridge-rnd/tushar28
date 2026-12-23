import { ApplicationConfig, inject, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding, withViewTransitions } from '@angular/router';

import { routes } from './app.routes';
import { AuthService } from './core/auth/auth.service';
import { sessionExpiredInterceptor } from './core/auth/session-expired.interceptor';
import { ACCESS_TOKEN, API_INTERCEPTORS } from './core/http/interceptors';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(
      routes,
      // Binds route params (/quotes/:id → `id`) and query params to component inputs.
      withComponentInputBinding(),
      // Each navigation runs inside document.startViewTransition(); elements that share a
      // view-transition-name (a card and the detail's quote) morph from one page to the other.
      withViewTransitions(),
    ),
    // Day 15's authInterceptor attaches whatever this returns; now it's the signed-in JWT.
    {
      provide: ACCESS_TOKEN,
      useFactory: () => {
        const auth = inject(AuthService);
        return () => auth.token();
      },
    },
    // 401 → sign out and go to /login (outermost), then Day 15's auth header, retry, ProblemDetails → ApiError.
    provideHttpClient(withInterceptors([sessionExpiredInterceptor, ...API_INTERCEPTORS])),
  ],
};

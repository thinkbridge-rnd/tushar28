import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding, withViewTransitions } from '@angular/router';

import { routes } from './app.routes';
import { sessionExpiredInterceptor } from './core/auth/session-expired.interceptor';
import { API_INTERCEPTORS } from './core/http/interceptors';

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
    // 401 → forget the user (outermost), then ProblemDetails → ApiError and retry. No auth header:
    // the browser sends the Static Web Apps session cookie to /api by itself.
    provideHttpClient(withInterceptors([sessionExpiredInterceptor, ...API_INTERCEPTORS])),
  ],
};

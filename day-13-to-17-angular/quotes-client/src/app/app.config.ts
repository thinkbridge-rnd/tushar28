import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';

import { routes } from './app.routes';
import { API_INTERCEPTORS } from './core/http/interceptors';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Binds the ?quote= query param to QuotesPageComponent's `quote` input.
    provideRouter(routes, withComponentInputBinding()),
    // Auth header, retry of GETs with backoff, ProblemDetails → ApiError (core/http/interceptors.ts).
    provideHttpClient(withInterceptors(API_INTERCEPTORS)),
  ],
};

import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';

import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Binds the ?quote= query param to QuotesPageComponent's `quote` input.
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(),
  ],
};

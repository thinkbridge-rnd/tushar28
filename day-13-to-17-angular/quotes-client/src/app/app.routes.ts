import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';

/**
 * Every page is lazy: its component (and everything only it imports) is a separate JS chunk,
 * downloaded the first time the route is visited.
 */
export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Quotes · QuoteHub',
    loadComponent: () =>
      import('./features/quotes/pages/quotes-page/quotes-page.component').then((m) => m.QuotesPageComponent),
  },
  {
    // :id is QuoteResponse.id from the Day-2 API: an int, fetched with GET /api/quotes/{id:int}.
    // The router does not validate it; the page treats anything but a positive integer as "not found".
    path: 'quotes/:id',
    title: 'Quote · QuoteHub',
    // Guards run before loadComponent: signed out, the detail chunk is never downloaded.
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/quotes/pages/quote-detail-page/quote-detail-page.component').then(
        (m) => m.QuoteDetailPageComponent,
      ),
  },
  {
    path: 'login',
    title: 'Sign in · QuoteHub',
    loadComponent: () => import('./features/auth/login-page/login-page.component').then((m) => m.LoginPageComponent),
  },
  { path: '**', redirectTo: '' },
];

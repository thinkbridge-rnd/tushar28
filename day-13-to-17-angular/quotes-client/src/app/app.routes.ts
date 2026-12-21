import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./features/quotes/pages/quotes-page/quotes-page.component').then((m) => m.QuotesPageComponent),
  },
  { path: '**', redirectTo: '' },
];

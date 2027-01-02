import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';
import { signedInGuard, signedOutGuard } from './core/auth/guards';

export const routes: Routes = [
  {
    path: 'sign-in',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./features/auth/sign-in').then((m) => m.SignIn),
    data: { mode: 'sign-in' },
  },
  {
    path: 'sign-up',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./features/auth/sign-in').then((m) => m.SignIn),
    data: { mode: 'sign-up' },
  },
  {
    path: 'invite',
    loadComponent: () => import('./features/auth/invite').then((m) => m.Invite),
  },
  {
    path: '',
    canActivate: [signedInGuard],
    loadComponent: () => import('./features/shell/shell').then((m) => m.Shell),
    children: [
      {
        path: '',
        pathMatch: 'full',
        loadComponent: () => import('./features/dashboard/dashboard').then((m) => m.DashboardPage),
      },
      {
        path: 'entries',
        loadComponent: () => import('./features/entries/entries-page').then((m) => m.EntriesPage),
      },
      {
        path: 'search',
        loadComponent: () => import('./features/entries/search-page').then((m) => m.SearchPage),
      },
      {
        path: 'cards',
        loadComponent: () => import('./features/cards/cards-page').then((m) => m.CardsPage),
      },
      {
        path: 'budget',
        loadComponent: () => import('./features/budget/budget-page').then((m) => m.BudgetPage),
      },
      {
        path: 'reports',
        loadComponent: () => import('./features/reports/reports-page').then((m) => m.ReportsPage),
      },
      {
        path: 'recurrences',
        loadComponent: () =>
          import('./features/recurrences/recurrences-page').then((m) => m.RecurrencesPage),
      },
      {
        path: 'accounts',
        loadComponent: () =>
          import('./features/accounts/accounts-page').then((m) => m.AccountsPage),
      },
      {
        path: 'categories',
        loadComponent: () =>
          import('./features/categories/categories-page').then((m) => m.CategoriesPage),
      },
      {
        path: 'import',
        redirectTo: () => inject(Router).parseUrl('/settings?section=import'),
      },
      {
        path: 'settings',
        loadComponent: () =>
          import('./features/settings/settings-page').then((m) => m.SettingsPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];

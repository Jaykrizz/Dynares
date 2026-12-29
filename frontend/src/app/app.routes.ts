import { Routes } from '@angular/router';
import { authGuard, guestGuard, leaveGuard } from './core/auth.guards';

export const routes: Routes = [
  {
    path: '',
    title: 'DynaRes',
    loadComponent: () => import('./features/home/home').then((m) => m.Home),
  },
  {
    path: 'signup',
    title: 'Sign up · DynaRes',
    canActivate: [guestGuard],
    loadComponent: () => import('./features/auth/signup').then((m) => m.Signup),
  },
  {
    path: 'login',
    title: 'Log in · DynaRes',
    canActivate: [guestGuard],
    loadComponent: () => import('./features/auth/login').then((m) => m.Login),
  },
  {
    path: 'verify-email',
    title: 'Verify email · DynaRes',
    loadComponent: () => import('./features/auth/verify-email').then((m) => m.VerifyEmail),
  },
  {
    path: 'forgot-password',
    title: 'Forgot password · DynaRes',
    canActivate: [guestGuard],
    loadComponent: () => import('./features/auth/forgot-password').then((m) => m.ForgotPassword),
  },
  {
    path: 'reset-password',
    title: 'Reset password · DynaRes',
    loadComponent: () => import('./features/auth/reset-password').then((m) => m.ResetPassword),
  },
  {
    path: 'dashboard',
    title: 'Dashboard · DynaRes',
    canActivate: [authGuard],
    loadComponent: () => import('./features/dashboard/dashboard').then((m) => m.Dashboard),
  },
  {
    path: 'resumes/:id',
    title: 'Edit resume · DynaRes',
    canActivate: [authGuard],
    canDeactivate: [leaveGuard],
    loadComponent: () => import('./features/editor/editor').then((m) => m.Editor),
  },
  {
    path: 'settings',
    title: 'Settings · DynaRes',
    canActivate: [authGuard],
    loadComponent: () => import('./features/settings/settings').then((m) => m.Settings),
  },
  {
    path: 'privacy',
    title: 'Privacy policy · DynaRes',
    loadComponent: () => import('./features/legal/privacy').then((m) => m.Privacy),
  },
  {
    path: 'terms',
    title: 'Terms · DynaRes',
    loadComponent: () => import('./features/legal/terms').then((m) => m.Terms),
  },
  { path: '**', redirectTo: '' },
];

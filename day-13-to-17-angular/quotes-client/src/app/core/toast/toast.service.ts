import { Injectable, signal } from '@angular/core';

export type ToastKind = 'success' | 'error' | 'info';

export interface Toast {
  id: number;
  kind: ToastKind;
  title: string;
  message?: string;
}

const MAX_VISIBLE = 4;
const DURATION_MS: Record<ToastKind, number> = { success: 4000, info: 4000, error: 7000 };

/** App-wide toast queue. Anything can call success()/error(); <app-toast-container> renders it. */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private readonly _toasts = signal<Toast[]>([]);
  readonly toasts = this._toasts.asReadonly();
  private nextId = 1;

  success(title: string, message?: string): void {
    this.show('success', title, message);
  }

  error(title: string, message?: string): void {
    this.show('error', title, message);
  }

  info(title: string, message?: string): void {
    this.show('info', title, message);
  }

  dismiss(id: number): void {
    this._toasts.update((toasts) => toasts.filter((t) => t.id !== id));
  }

  private show(kind: ToastKind, title: string, message?: string): void {
    const toast: Toast = { id: this.nextId++, kind, title, message };
    this._toasts.update((toasts) => [...toasts, toast].slice(-MAX_VISIBLE));
    // Zoneless: no zone notices this timer, but the signal write inside dismiss()
    // is what schedules change detection, so the toast still disappears.
    setTimeout(() => this.dismiss(toast.id), DURATION_MS[kind]);
  }
}

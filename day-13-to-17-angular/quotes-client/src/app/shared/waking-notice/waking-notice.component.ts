import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';

/** Longer than an awake backend takes to answer, so a normal load never shows the notice. */
export const WAKING_NOTICE_DELAY_MS = 3000;

/**
 * Put this where something is loading. The backend scales to zero when idle, and the browser can't
 * ask whether it is asleep, so a slow answer is the sign: the notice appears after a few seconds
 * and goes away with the loading state that contains it.
 */
@Component({
  selector: 'app-waking-notice',
  // The live region is there from the start: screen readers announce text added to it later.
  template: `
    <div role="status">
      @if (visible()) {
        <div class="mx-auto mb-8 flex max-w-xl items-center gap-4 rounded-2xl border border-indigo-200 bg-indigo-50 px-5 py-4">
          <span
            class="size-5 shrink-0 animate-spin rounded-full border-2 border-indigo-200 border-t-indigo-600"
            aria-hidden="true"
          ></span>
          <div>
            <p class="font-semibold text-slate-900">Starting the backend…</p>
            <p class="mt-0.5 text-sm text-slate-600">
              It sleeps when nobody is using it. This can take about a minute, and the page will load by itself.
            </p>
          </div>
        </div>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class WakingNoticeComponent {
  protected readonly visible = signal(false);

  constructor() {
    const timer = setTimeout(() => this.visible.set(true), WAKING_NOTICE_DELAY_MS);
    inject(DestroyRef).onDestroy(() => clearTimeout(timer));
  }
}

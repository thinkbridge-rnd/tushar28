import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { WAKING_NOTICE_DELAY_MS, WakingNoticeComponent } from './waking-notice.component';

describe('WakingNoticeComponent', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  function render() {
    const fixture = TestBed.createComponent(WakingNoticeComponent);
    fixture.detectChanges();
    return { fixture, text: () => (fixture.nativeElement as HTMLElement).textContent!.trim() };
  }

  it('stays hidden during a normal load', () => {
    const { fixture, text } = render();
    vi.advanceTimersByTime(WAKING_NOTICE_DELAY_MS - 1);
    fixture.detectChanges();
    expect(text()).toBe('');
  });

  it('says the backend is starting when loading is slow', () => {
    const { fixture, text } = render();
    vi.advanceTimersByTime(WAKING_NOTICE_DELAY_MS);
    fixture.detectChanges();
    expect(text()).toContain('Starting the backend');
  });

  it('cancels its timer when loading ends first', () => {
    const { fixture } = render();
    fixture.destroy();
    expect(vi.getTimerCount()).toBe(0);
  });
});

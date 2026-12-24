import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { authGuard, safeReturnUrl } from './auth.guard';
import { AuthService } from './auth.service';

describe('authGuard', () => {
  function run(authenticated: boolean, url = '/quotes/7'): Promise<boolean | UrlTree> {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: AuthService, useValue: { isAuthenticated: async () => authenticated } }],
    });
    return TestBed.runInInjectionContext(
      () => authGuard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot) as Promise<boolean | UrlTree>,
    );
  }

  it('lets a signed-in user through', async () => {
    expect(await run(true)).toBe(true);
  });

  it('redirects a signed-out user to /login, remembering where they were going', async () => {
    const result = await run(false, '/quotes/7');
    expect(result).toBeInstanceOf(UrlTree);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/login?returnUrl=%2Fquotes%2F7');
  });
});

describe('safeReturnUrl', () => {
  it('keeps in-app paths', () => {
    expect(safeReturnUrl('/quotes/7')).toBe('/quotes/7');
  });

  it.each([undefined, null, '', 'https://evil.example', '//evil.example', '/\\evil.example', 'quotes/7'])(
    'falls back to the list for %s',
    (value) => {
      expect(safeReturnUrl(value)).toBe('/');
    },
  );
});

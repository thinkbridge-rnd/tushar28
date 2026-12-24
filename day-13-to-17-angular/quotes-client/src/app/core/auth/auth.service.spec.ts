import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuthService } from './auth.service';

const PRINCIPAL = {
  identityProvider: 'aad',
  userId: 'abc123',
  userDetails: 'someone@example.com',
  userRoles: ['anonymous', 'authenticated'],
};

describe('AuthService', () => {
  let auth: AuthService;
  let backend: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    auth = TestBed.inject(AuthService);
    backend = TestBed.inject(HttpTestingController);
  });

  it('is signed in when /.auth/me has a principal, and isAuthenticated() waits for that answer', async () => {
    const authenticated = auth.isAuthenticated();
    expect(auth.checked()).toBe(false);

    backend.expectOne('/.auth/me').flush({ clientPrincipal: PRINCIPAL });
    expect(await authenticated).toBe(true);
    expect(auth.user()).toEqual({ name: 'someone@example.com' });
  });

  it('is signed out when clientPrincipal is null', async () => {
    backend.expectOne('/.auth/me').flush({ clientPrincipal: null });
    expect(await auth.isAuthenticated()).toBe(false);
    expect(auth.user()).toBeNull();
  });

  it('is signed out when /.auth/me fails, instead of blocking the app', async () => {
    backend.expectOne('/.auth/me').error(new ProgressEvent('error'));
    expect(await auth.isAuthenticated()).toBe(false);
    expect(auth.checked()).toBe(true);
  });

  it('forgets the user when the session expires', async () => {
    backend.expectOne('/.auth/me').flush({ clientPrincipal: PRINCIPAL });
    await auth.isAuthenticated();
    auth.sessionExpired();
    expect(await auth.isAuthenticated()).toBe(false);
  });

  it('sends the user back to the page they came from, as an absolute URL on this site', () => {
    backend.expectOne('/.auth/me').flush({ clientPrincipal: null });
    const url = new URL(auth.signInUrl('/quotes/7'), location.origin);
    expect(url.pathname).toBe('/.auth/login/aad');
    expect(url.searchParams.get('post_login_redirect_uri')).toBe(`${location.origin}/quotes/7`);
  });
});

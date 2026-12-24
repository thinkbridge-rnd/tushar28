import { HttpBackend, HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, catchError, firstValueFrom, map, of } from 'rxjs';

/** What Static Web Apps answers at GET /.auth/me. clientPrincipal is null when signed out. */
interface AuthMeResponse {
  clientPrincipal: { userId: string; userDetails: string; userRoles: string[] } | null;
}

export interface SignedInUser {
  /** The Microsoft account's email or user name: for display only. */
  name: string;
}

/**
 * Who is signed in. Static Web Apps runs the Microsoft sign-in and keeps the session in an
 * HttpOnly cookie, so the app never sees a token or a password: it only asks /.auth/me.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  // Built on HttpBackend to skip the app's interceptors: they are for /api, and one injects this service.
  private readonly http = new HttpClient(inject(HttpBackend));

  /** undefined until /.auth/me has answered. */
  private readonly _user = signal<SignedInUser | null | undefined>(undefined);
  readonly user = this._user.asReadonly();
  /** False while we don't know yet: the navbar shows neither "Sign in" nor a name until then. */
  readonly checked = computed(() => this._user() !== undefined);

  private readonly firstCheck = firstValueFrom(this.fetchUser()).then((user) => this._user.set(user));

  /** Waits for the first /.auth/me answer, so a reload on a guarded page doesn't bounce to /login. */
  async isAuthenticated(): Promise<boolean> {
    await this.firstCheck;
    return !!this._user();
  }

  /** The API said 401: the session cookie has expired. */
  sessionExpired(): void {
    this._user.set(null);
  }

  /** A full page load, not a route: Static Web Apps handles it. `returnPath` must be an in-app path. */
  signInUrl(returnPath: string): string {
    return `/.auth/login/aad?post_login_redirect_uri=${encodeURIComponent(location.origin + returnPath)}`;
  }

  signOutUrl(): string {
    return `/.auth/logout?post_logout_redirect_uri=${encodeURIComponent(location.origin + '/')}`;
  }

  private fetchUser(): Observable<SignedInUser | null> {
    return this.http.get<AuthMeResponse>('/.auth/me').pipe(
      map(({ clientPrincipal: user }) =>
        user?.userRoles.includes('authenticated') ? { name: user.userDetails } : null,
      ),
      // No answer, or not JSON (plain `ng serve` has no /.auth): browse signed out.
      catchError(() => of(null)),
    );
  }
}

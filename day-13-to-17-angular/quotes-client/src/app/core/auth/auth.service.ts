import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/**
 * Exact shape of LoginResponse from the Day-2 JWT API (day-2/jwt-authentication/QuotesApi).
 * The C# record renames its properties with [JsonPropertyName]: the keys are snake_case,
 * NOT the camelCase ASP.NET Core would normally send.
 */
interface LoginResponse {
  access_token: string;
  refresh_token: string;
  /** Seconds (900). We read `exp` from the token instead, so a reload knows the expiry too. */
  expires_in: number;
}

/** The claims we use from the access token (AuthService.GenerateAccessToken in the API). */
interface TokenClaims {
  email: string;
  /** Unix seconds. The API validates with ClockSkew = 0, so this is the hard limit. */
  exp: number;
}

/** Same key the Day 15 auth interceptor read, so a token saved by an older build still works. */
const TOKEN_STORAGE_KEY = 'quotehub.accessToken';

/**
 * Signed-in state for the whole app. The token is the only source of truth: the email shown
 * in the navbar and the expiry the guard checks are both read from its payload.
 * The refresh token is not kept: when the 15-minute access token runs out, the user signs in again.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);

  private readonly _token = signal<string | null>(null);
  private readonly claims = computed(() => decodeClaims(this._token()));
  private expiryTimer: ReturnType<typeof setTimeout> | undefined;

  /** null when signed out. Sent as "Authorization: Bearer …" by authInterceptor. */
  readonly token = this._token.asReadonly();
  /** null when signed out. The navbar shows it; the guard uses isAuthenticated(), which also checks expiry. */
  readonly email = computed(() => this.claims()?.email ?? null);

  constructor() {
    this.setToken(readStoredToken());
  }

  /**
   * True only for a token that is still valid right now. A computed signal can't see the clock
   * moving, so the guard calls this method instead of reading a signal.
   */
  isAuthenticated(): boolean {
    const claims = this.claims();
    if (claims && claims.exp * 1000 > Date.now()) return true;
    if (this._token() !== null) this.logout(); // expired: don't keep showing the email
    return false;
  }

  /** POST /api/auth/login. Throws ApiError on failure (401 = wrong email or password). */
  async login(email: string, password: string): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<LoginResponse>('/api/auth/login', { email: email.trim(), password }),
    );
    if (!decodeClaims(response.access_token)) throw new Error('The API returned an unreadable access token.');
    this.setToken(response.access_token);
  }

  /** The API has no logout/revoke endpoint: signing out only forgets the token here. */
  logout(): void {
    this.setToken(null);
  }

  private setToken(token: string | null): void {
    const claims = decodeClaims(token);
    if (claims === null || claims.exp * 1000 <= Date.now()) token = null;

    this._token.set(token);
    try {
      if (token) sessionStorage.setItem(TOKEN_STORAGE_KEY, token);
      else sessionStorage.removeItem(TOKEN_STORAGE_KEY);
    } catch {
      // Storage blocked: still signed in for this page load.
    }

    // Sign out on our own when the token expires, so the navbar doesn't show a dead session.
    clearTimeout(this.expiryTimer);
    if (token && claims) this.expiryTimer = setTimeout(() => this.logout(), claims.exp * 1000 - Date.now());
  }
}

function readStoredToken(): string | null {
  try {
    return sessionStorage.getItem(TOKEN_STORAGE_KEY);
  } catch {
    return null;
  }
}

/**
 * Reads (does not verify) the JWT payload. Verifying the signature is the API's job; the client
 * only needs the email to display and `exp` to avoid sending a token it knows is dead.
 */
function decodeClaims(token: string | null): TokenClaims | null {
  if (!token) return null;
  try {
    const payload = token.split('.')[1];
    const json = atob(payload.replace(/-/g, '+').replace(/_/g, '/'));
    const claims = JSON.parse(json) as Partial<TokenClaims>;
    return typeof claims.email === 'string' && typeof claims.exp === 'number'
      ? { email: claims.email, exp: claims.exp }
      : null;
  } catch {
    return null;
  }
}

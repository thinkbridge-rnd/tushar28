import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { safeReturnUrl } from '../../../core/auth/auth.guard';

/**
 * /login (lazy). Hands over to Microsoft sign-in, which comes back to ?returnUrl=
 * (set by authGuard, the navbar, or the detail page on a 401), or the list.
 */
@Component({
  selector: 'app-login-page',
  imports: [RouterLink],
  templateUrl: './login-page.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginPageComponent {
  private readonly auth = inject(AuthService);

  /** ?returnUrl=, bound by withComponentInputBinding(). Untrusted: checked by safeReturnUrl. */
  readonly returnUrl = input<string | undefined>();

  protected readonly signInUrl = computed(() => this.auth.signInUrl(safeReturnUrl(this.returnUrl())));
}

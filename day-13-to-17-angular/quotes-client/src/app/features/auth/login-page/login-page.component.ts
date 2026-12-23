import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { safeReturnUrl } from '../../../core/auth/auth.guard';
import { ApiError } from '../../../core/http/api-error';
import { describeError } from '../../quotes/data/quote-store';

/**
 * /login (lazy). POST /api/auth/login with { email, password }, then back to ?returnUrl=
 * (set by authGuard or the session-expired interceptor), or the list.
 */
@Component({
  selector: 'app-login-page',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './login-page.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginPageComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** ?returnUrl=, bound by withComponentInputBinding(). Untrusted: checked by safeReturnUrl. */
  readonly returnUrl = input<string | undefined>();

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  protected readonly submitting = signal(false);
  protected readonly errorMessage = signal<string | null>(null);

  protected async submit(): Promise<void> {
    if (this.submitting()) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.submitting.set(true);
    this.errorMessage.set(null);
    try {
      const { email, password } = this.form.getRawValue();
      await this.auth.login(email, password);
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()), { replaceUrl: true });
    } catch (error) {
      // The API answers a bad login with a bare 401, which ApiError words as "please sign in":
      // wrong here, so say what actually happened.
      this.errorMessage.set(
        error instanceof ApiError && error.kind === 'unauthorized'
          ? 'Wrong email or password.'
          : describeError(error),
      );
      this.form.controls.password.reset();
    } finally {
      this.submitting.set(false);
    }
  }
}

import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/auth/auth.service';
import { ToastService } from '../../../../core/toast/toast.service';

@Component({
  selector: 'app-navbar',
  imports: [RouterLink],
  templateUrl: './navbar.component.html',
  styleUrl: './navbar.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NavbarComponent {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  readonly heading = input('Quotes');
  readonly showAdd = input(true);
  readonly addQuote = output<void>();

  /** Sign in, then come back to the page we're on. */
  protected signInLink(): { returnUrl: string } {
    return { returnUrl: this.router.url };
  }

  /**
   * A guard only runs when a navigation starts, so signing out on /quotes/:id would leave the
   * protected page on screen. Going to the public list avoids that.
   */
  protected logout(): void {
    this.auth.logout();
    this.toast.info('Signed out');
    if (this.router.url.startsWith('/quotes/')) void this.router.navigateByUrl('/');
  }
}

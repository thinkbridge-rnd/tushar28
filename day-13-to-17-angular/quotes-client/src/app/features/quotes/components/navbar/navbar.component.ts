import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/auth/auth.service';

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

  readonly heading = input('Quotes');
  readonly showAdd = input(true);
  readonly addQuote = output<void>();

  /** Sign in, then come back to the page we're on. */
  protected signInLink(): { returnUrl: string } {
    return { returnUrl: this.router.url };
  }
}

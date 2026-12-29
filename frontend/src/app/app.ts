import { Component, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { BeforeLogout } from './core/auth.guards';
import { AuthService } from './core/auth.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly beforeLogout = inject(BeforeLogout);

  protected async logout(): Promise<void> {
    await this.beforeLogout.handler?.();
    await this.auth.logout().catch(() => undefined);
    await this.router.navigateByUrl('/login');
  }
}

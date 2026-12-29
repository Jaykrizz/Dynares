import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { SystemStatus, SystemStatusService } from '../../core/system-status.service';
import { environment } from '../../../environments/environment';

@Component({
  selector: 'app-home',
  standalone: true,
  imports: [RouterLink],
  templateUrl: './home.html',
  styleUrl: './home.scss',
})
export class Home {
  private readonly statusService = inject(SystemStatusService);

  protected readonly auth = inject(AuthService);
  protected readonly showStatus = environment.name === 'development';
  protected readonly appEnvironment = environment.name;
  protected readonly loading = signal(false);
  protected readonly failed = signal(false);
  protected readonly status = signal<SystemStatus | null>(null);

  constructor() {
    if (this.showStatus) {
      this.refresh();
    }
  }

  protected refresh(): void {
    this.loading.set(true);
    this.statusService.getStatus().subscribe({
      next: (status) => {
        this.status.set(status);
        this.failed.set(false);
        this.loading.set(false);
      },
      error: () => {
        this.status.set(null);
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }
}

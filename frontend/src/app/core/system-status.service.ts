import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable, timeout } from 'rxjs';
import { environment } from '../../environments/environment';

export interface SystemStatus {
  name: string;
  environment: string;
  database: {
    connected: boolean;
    latestMigration: string | null;
    pendingMigrations: number;
  };
}

@Injectable({ providedIn: 'root' })
export class SystemStatusService {
  private readonly http = inject(HttpClient);

  getStatus(): Observable<SystemStatus> {
    return this.http
      .get<SystemStatus>(`${environment.apiBaseUrl}/api/system/status`)
      .pipe(timeout(8000));
  }
}

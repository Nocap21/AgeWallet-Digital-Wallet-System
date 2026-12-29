import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

@Component({
  selector: 'app-admin-layout',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  template: `
    <div class="admin-header">
      <h1>Admin Console</h1>
      <nav class="admin-nav" aria-label="Admin navigation">
        <a
          routerLink="/admin"
          routerLinkActive="active"
          [routerLinkActiveOptions]="{ exact: true }"
          class="admin-tab"
        >
          Dashboard
        </a>
        <a routerLink="/admin/users" routerLinkActive="active" class="admin-tab">Users</a>
        <a routerLink="/admin/transactions" routerLinkActive="active" class="admin-tab">
          Transactions
        </a>
      </nav>
    </div>

    <router-outlet />
  `,
  styles: [
    `
      .admin-header {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        justify-content: space-between;
        gap: 1rem;
        margin-bottom: 1.25rem;
      }

      .admin-header h1 {
        margin: 0;
        font-size: 1.4rem;
      }

      .admin-nav {
        display: flex;
        flex-wrap: wrap;
        gap: 0.5rem;
      }

      .admin-tab {
        padding: 0.45rem 0.9rem;
        border-radius: 6px;
        text-decoration: none;
        font-weight: 600;
        font-size: 0.9rem;
        color: var(--text);
        background: var(--surface);
        border: 1px solid var(--border);
      }

      .admin-tab:hover {
        background: #f0f2f5;
      }

      .admin-tab.active {
        background: var(--primary);
        color: #fff;
        border-color: var(--primary);
      }
    `,
  ],
})
export class AdminLayoutComponent {}

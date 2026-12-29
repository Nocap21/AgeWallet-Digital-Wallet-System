import { Routes } from '@angular/router';
import { adminRoleGuard, guestGuard, userRoleGuard } from './core/guards/auth.guard';
import { AdminDashboardComponent } from './features/admin/admin-dashboard.component';
import { AdminLayoutComponent } from './features/admin/admin-layout.component';
import { AdminTransactionsComponent } from './features/admin/admin-transactions.component';
import { AdminUsersComponent } from './features/admin/admin-users.component';
import { LoginComponent } from './features/auth/login.component';
import { RegisterComponent } from './features/auth/register.component';
import { WalletTransactionsComponent } from './features/wallet/transactions/wallet-transactions.component';
import { WalletComponent } from './features/wallet/wallet.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent, canActivate: [guestGuard] },
  { path: 'register', component: RegisterComponent, canActivate: [guestGuard] },
  { path: 'wallet', component: WalletComponent, canActivate: [userRoleGuard] },
  {
    path: 'wallet/transactions',
    component: WalletTransactionsComponent,
    canActivate: [userRoleGuard],
  },
  {
    path: 'admin',
    component: AdminLayoutComponent,
    canActivate: [adminRoleGuard],
    children: [
      { path: '', component: AdminDashboardComponent },
      { path: 'users', component: AdminUsersComponent },
      { path: 'transactions', component: AdminTransactionsComponent },
    ],
  },
  { path: '', pathMatch: 'full', redirectTo: 'wallet' },
  { path: '**', redirectTo: 'wallet' },
];

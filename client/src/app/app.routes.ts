import { Routes } from '@angular/router';
import { adminRoleGuard, guestGuard, userRoleGuard } from './core/guards/auth.guard';
import { AdminPlaceholderComponent } from './features/admin/admin-placeholder.component';
import { LoginComponent } from './features/auth/login.component';
import { RegisterComponent } from './features/auth/register.component';
import { WalletComponent } from './features/wallet/wallet.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent, canActivate: [guestGuard] },
  { path: 'register', component: RegisterComponent, canActivate: [guestGuard] },
  { path: 'wallet', component: WalletComponent, canActivate: [userRoleGuard] },
  { path: 'admin', component: AdminPlaceholderComponent, canActivate: [adminRoleGuard] },
  { path: '', pathMatch: 'full', redirectTo: 'wallet' },
  { path: '**', redirectTo: 'wallet' },
];

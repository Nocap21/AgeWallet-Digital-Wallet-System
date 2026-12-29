import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ParsedApiError, parseApiError } from '../../core/models/problem-details';
import { AuthService } from '../../core/services/auth.service';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <div class="card" style="max-width: 440px; margin: 2rem auto;">
      <h1 style="margin-top: 0;">Login</h1>

      @if (apiError(); as err) {
        <div class="alert alert-error" role="alert">
          <div>{{ err.message }}</div>
          @for (fe of err.fieldErrors; track fe) {
            <div>{{ fe }}</div>
          }
        </div>
      }

      <form [formGroup]="form" (ngSubmit)="submit()">
        <div class="form-group">
          <label for="login-email">Email</label>
          <input id="login-email" type="email" formControlName="email" autocomplete="email" />
          @if (form.controls.email.touched && form.controls.email.errors) {
            <span class="field-error">
              @if (form.controls.email.errors['required']) {
                Email is required.
              } @else if (form.controls.email.errors['email']) {
                Enter a valid email address.
              }
            </span>
          }
        </div>

        <div class="form-group">
          <label for="login-password">Password</label>
          <input
            id="login-password"
            type="password"
            formControlName="password"
            autocomplete="current-password"
          />
          @if (form.controls.password.touched && form.controls.password.errors?.['required']) {
            <span class="field-error">Password is required.</span>
          }
        </div>

        <button type="submit" class="btn" [disabled]="submitting()">
          {{ submitting() ? 'Signing in...' : 'Login' }}
        </button>
      </form>

      <p style="margin-bottom: 0; margin-top: 1rem; font-size: 0.9rem;">
        Don't have an account? <a routerLink="/register">Register</a>
      </p>
    </div>
  `,
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly submitting = signal(false);
  protected readonly apiError = signal<ParsedApiError | null>(null);

  protected readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
  });

  submit(): void {
    this.apiError.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);
    const { email, password } = this.form.getRawValue();
    this.authService.login({ email: email.trim(), password }).subscribe({
      next: (res) => {
        this.submitting.set(false);
        void this.router.navigate([res.user.role === 'Admin' ? '/admin' : '/wallet']);
      },
      error: (err) => {
        this.submitting.set(false);
        this.apiError.set(parseApiError(err));
      },
    });
  }
}

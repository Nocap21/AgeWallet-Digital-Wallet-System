import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ParsedApiError, parseApiError } from '../../core/models/problem-details';
import { AuthService } from '../../core/services/auth.service';

@Component({
  selector: 'app-register',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <div class="card" style="max-width: 440px; margin: 2rem auto;">
      <h1 style="margin-top: 0;">Register</h1>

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
          <label for="reg-name">Full name</label>
          <input id="reg-name" type="text" formControlName="fullName" autocomplete="name" />
          @if (form.controls.fullName.touched && form.controls.fullName.errors) {
            <span class="field-error">
              @if (form.controls.fullName.errors['required']) {
                Full name is required.
              } @else if (form.controls.fullName.errors['maxlength']) {
                Full name must be at most 200 characters.
              }
            </span>
          }
        </div>

        <div class="form-group">
          <label for="reg-email">Email</label>
          <input id="reg-email" type="email" formControlName="email" autocomplete="email" />
          @if (form.controls.email.touched && form.controls.email.errors) {
            <span class="field-error">
              @if (form.controls.email.errors['required']) {
                Email is required.
              } @else if (form.controls.email.errors['email']) {
                Enter a valid email address.
              } @else if (form.controls.email.errors['maxlength']) {
                Email must be at most 256 characters.
              }
            </span>
          }
        </div>

        <div class="form-group">
          <label for="reg-password">Password</label>
          <input
            id="reg-password"
            type="password"
            formControlName="password"
            autocomplete="new-password"
          />
          @if (form.controls.password.touched && form.controls.password.errors) {
            <span class="field-error">
              @if (form.controls.password.errors['required']) {
                Password is required.
              } @else if (form.controls.password.errors['minlength']) {
                Password must be at least 8 characters.
              } @else if (form.controls.password.errors['maxlength']) {
                Password must be at most 128 characters.
              }
            </span>
          }
        </div>

        <button type="submit" class="btn" [disabled]="submitting()">
          {{ submitting() ? 'Creating account...' : 'Register' }}
        </button>
      </form>

      <p style="margin-bottom: 0; margin-top: 1rem; font-size: 0.9rem;">
        Already have an account? <a routerLink="/login">Login</a>
      </p>
    </div>
  `,
})
export class RegisterComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly submitting = signal(false);
  protected readonly apiError = signal<ParsedApiError | null>(null);

  protected readonly form = this.fb.nonNullable.group({
    fullName: ['', [Validators.required, Validators.maxLength(200)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
    password: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128)]],
  });

  submit(): void {
    this.apiError.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);
    const { fullName, email, password } = this.form.getRawValue();
    this.authService
      .register({
        fullName: fullName.trim(),
        email: email.trim(),
        password,
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          void this.router.navigate(['/wallet']);
        },
        error: (err) => {
          this.submitting.set(false);
          this.apiError.set(parseApiError(err));
        },
      });
  }
}

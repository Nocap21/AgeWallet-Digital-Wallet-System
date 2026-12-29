import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';

function isApiUrl(url: string): boolean {
  return url === '/api' || url.startsWith('/api/');
}

function isLoginUrl(url: string): boolean {
  return url === '/api/auth/login' || url.startsWith('/api/auth/login?');
}

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const authService = inject(AuthService);

  let outgoing = req;
  if (isApiUrl(req.url)) {
    const token = authService.getToken();
    if (token) {
      outgoing = req.clone({
        setHeaders: {
          Authorization: `Bearer ${token}`,
        },
      });
    }
  }

  return next(outgoing).pipe(
    catchError((error: unknown) => {
      if (
        error instanceof HttpErrorResponse &&
        error.status === 401 &&
        isApiUrl(req.url) &&
        !isLoginUrl(req.url)
      ) {
        authService.logout(true);
      }

      return throwError(() => error);
    }),
  );
};

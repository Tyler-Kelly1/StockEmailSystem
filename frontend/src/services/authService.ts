import type { APIResponse } from '@/types/api';
import type { AuthUser, LoginRequest, RegisterRequest } from '@/types/auth';
import { requestJson, requestVoid } from './httpClient';

export const authService = {
  getMe(): Promise<APIResponse<AuthUser>> {
    return requestJson<AuthUser>('/api/auth/me', {
      method: 'GET',
      statusMessages: {
        401: 'You are not signed in.',
        500: 'Unable to verify your session right now. Please try again.',
      },
    });
  },

  fetchCsrf(): Promise<APIResponse<void>> {
    return requestVoid('/api/auth/csrf', {
      method: 'GET',
    });
  },

  register(payload: RegisterRequest): Promise<APIResponse<AuthUser>> {
    return requestJson<AuthUser>('/api/auth/register', {
      method: 'POST',
      body: payload,
      ensureCsrf: true,
      statusMessages: {
        400: 'Please check your username, email, and password requirements.',
        403: 'Security token expired. Please submit the form again.',
        409: 'Email or username is already registered.',
      },
    });
  },

  login(payload: LoginRequest): Promise<APIResponse<AuthUser>> {
    return requestJson<AuthUser>('/api/auth/login', {
      method: 'POST',
      body: payload,
      ensureCsrf: true,
      statusMessages: {
        400: 'Please enter both your email/username and password.',
        401: 'Invalid email/username or password.',
        403: 'Security token expired. Please try signing in again.',
        423: 'This account is temporarily locked due to failed attempts. Please try again later.',
      },
    });
  },

  logout(): Promise<APIResponse<void>> {
    return requestVoid('/api/auth/logout', {
      method: 'POST',
      ensureCsrf: true,
      statusMessages: {
        403: 'Security token expired. Please refresh and try signing out again.',
      },
    });
  },
};

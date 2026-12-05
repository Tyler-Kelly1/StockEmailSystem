import type { APIResponse } from '@/types/api';
import type {
  AccountProfile,
  UpdatePasswordRequest,
  UpdateProfileRequest,
  UpdateSubscriptionRequest,
} from '@/types/account';
import { requestJson, requestVoid } from './httpClient';

export const accountService = {
  getAccount(): Promise<APIResponse<AccountProfile>> {
    return requestJson<AccountProfile>('/api/account', {
      method: 'GET',
      statusMessages: {
        401: 'Please sign in to view your account settings.',
      },
    });
  },

  updateProfile(
    payload: UpdateProfileRequest,
  ): Promise<APIResponse<AccountProfile>> {
    return requestJson<AccountProfile>('/api/account/profile', {
      method: 'PUT',
      body: payload,
      ensureCsrf: true,
      statusMessages: {
        400: 'Please enter a valid username and email address.',
        409: 'That email address or username is already in use.',
      },
    });
  },

  updatePassword(payload: UpdatePasswordRequest): Promise<APIResponse<void>> {
    return requestVoid('/api/account/password', {
      method: 'PUT',
      body: payload,
      ensureCsrf: true,
      statusMessages: {
        400: 'Current password is incorrect or the new password does not meet requirements.',
      },
    });
  },

  updateSubscription(
    payload: UpdateSubscriptionRequest,
  ): Promise<APIResponse<AccountProfile>> {
    return requestJson<AccountProfile>('/api/account/subscription', {
      method: 'PUT',
      body: payload,
      ensureCsrf: true,
      statusMessages: {
        400: 'Please choose a valid subscription plan.',
      },
    });
  },

  deleteAccount(): Promise<APIResponse<void>> {
    return requestVoid('/api/account', {
      method: 'DELETE',
      ensureCsrf: true,
      statusMessages: {
        401: 'Please sign in again to delete your account.',
      },
    });
  },
};

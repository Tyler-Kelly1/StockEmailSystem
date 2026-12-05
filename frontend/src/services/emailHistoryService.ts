import type { APIResponse } from '@/types/api';
import type { EmailHistoryResponse } from '@/types/history';
import { requestJson } from './httpClient';

export function createEmptyEmailHistory(): EmailHistoryResponse {
  return {
    items: [],
    stats: {
      totalSent: 0,
      lastSentAtUtc: null,
    },
  };
}

/**
 * Forward-compatible stubbed email history service.
 * Calls GET /api/history when available and falls back cleanly to an empty
 * typed stub if the backend endpoint has not been enabled yet (404 / 501).
 */
export const emailHistoryService = {
  async getHistory(): Promise<APIResponse<EmailHistoryResponse>> {
    const response = await requestJson<EmailHistoryResponse>('/api/history', {
      method: 'GET',
      statusMessages: {
        500: 'Unable to load email delivery history right now.',
      },
    });

    if (!response.success && (response.type === 404 || response.type === 501)) {
      return {
        success: true,
        data: createEmptyEmailHistory(),
      };
    }

    return response;
  },

  getStubbedHistory(): Promise<APIResponse<EmailHistoryResponse>> {
    return Promise.resolve({
      success: true,
      data: createEmptyEmailHistory(),
    });
  },
};

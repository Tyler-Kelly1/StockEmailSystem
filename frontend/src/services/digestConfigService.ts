import type { APIResponse } from '@/types/api';
import type {
  CreateDigestJobRequest,
  DigestJobDto,
  ReorderServicesRequest,
  UpdateDigestJobRequest,
} from '@/types/digest';
import { requestJson, requestVoid } from './httpClient';

export const digestConfigService = {
  getJobs(): Promise<APIResponse<DigestJobDto[]>> {
    return requestJson<DigestJobDto[]>('/api/digest/jobs', {
      method: 'GET',
      statusMessages: {
        500: 'Unable to load your scheduled digest jobs right now.',
      },
    });
  },

  createJob(
    payload: CreateDigestJobRequest,
  ): Promise<APIResponse<DigestJobDto>> {
    return requestJson<DigestJobDto>('/api/digest/jobs', {
      method: 'POST',
      body: payload,
      ensureCsrf: true,
      statusMessages: {
        400: 'Please choose a valid 30-minute Eastern Time slot and legal service sources.',
      },
    });
  },

  updateJob(
    jobId: string,
    payload: UpdateDigestJobRequest,
  ): Promise<APIResponse<DigestJobDto>> {
    return requestJson<DigestJobDto>(
      `/api/digest/jobs/${encodeURIComponent(jobId)}`,
      {
        method: 'PUT',
        body: payload,
        ensureCsrf: true,
        statusMessages: {
          400: 'Unable to save digest. Ensure all selected services use legal data sources and active services.',
          404: 'This digest job no longer exists.',
        },
      },
    );
  },

  reorderJobServices(
    jobId: string,
    payload: ReorderServicesRequest,
  ): Promise<APIResponse<DigestJobDto>> {
    return requestJson<DigestJobDto>(
      `/api/digest/jobs/${encodeURIComponent(jobId)}/order`,
      {
        method: 'PATCH',
        body: payload,
        ensureCsrf: true,
        statusMessages: {
          400: 'Unable to save the updated service order.',
          404: 'This digest job could not be found.',
        },
      },
    );
  },

  deleteJob(jobId: string): Promise<APIResponse<void>> {
    return requestVoid(`/api/digest/jobs/${encodeURIComponent(jobId)}`, {
      method: 'DELETE',
      ensureCsrf: true,
      statusMessages: {
        404: 'This digest job was already deleted.',
      },
    });
  },
};

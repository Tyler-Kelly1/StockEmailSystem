import type { APIResponse } from '@/types/api';
import type {
  CompatibilityMap,
  PublicDataSourceDto,
  PublicServiceDto,
  ValidSlotsResponse,
} from '@/types/catalog';
import { requestJson } from './httpClient';

/**
 * Public catalog API service.
 * Per frontend architecture rules, services, datasources, compatibility map,
 * and valid slots are intentionally fetched as separate API calls.
 */
export const catalogService = {
  getServices(): Promise<APIResponse<PublicServiceDto[]>> {
    return requestJson<PublicServiceDto[]>('/api/catalog/services', {
      method: 'GET',
      statusMessages: {
        500: 'Unable to load available services right now.',
      },
    });
  },

  getDataSources(): Promise<APIResponse<PublicDataSourceDto[]>> {
    return requestJson<PublicDataSourceDto[]>('/api/catalog/datasources', {
      method: 'GET',
      statusMessages: {
        500: 'Unable to load available data sources right now.',
      },
    });
  },

  getCompatibilityMap(): Promise<APIResponse<CompatibilityMap>> {
    return requestJson<CompatibilityMap>('/api/catalog/compatibility', {
      method: 'GET',
      statusMessages: {
        500: 'Unable to load service compatibility rules right now.',
      },
    });
  },

  getValidSlots(): Promise<APIResponse<ValidSlotsResponse>> {
    return requestJson<ValidSlotsResponse>('/api/catalog/slots', {
      method: 'GET',
      statusMessages: {
        500: 'Unable to load available Eastern Time slots right now.',
      },
    });
  },
};

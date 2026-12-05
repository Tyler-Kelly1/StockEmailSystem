import { computed, ref } from 'vue';
import { defineStore } from 'pinia';
import { catalogService } from '@/services/catalogService';
import type { APIResponse } from '@/types/api';
import type {
  CompatibilityMap,
  PublicDataSourceDto,
  PublicServiceDto,
} from '@/types/catalog';

export const useCatalogStore = defineStore('catalog', () => {
  const services = ref<PublicServiceDto[]>([]);
  const dataSources = ref<PublicDataSourceDto[]>([]);
  const compatibilityMap = ref<CompatibilityMap>({});
  const validSlots = ref<string[]>([]);
  const isLoaded = ref(false);
  const isLoading = ref(false);
  const errorMessage = ref<string | null>(null);
  const errorType = ref<number | null>(null);

  const activeServices = computed(() =>
    services.value
      .filter((item) => item.isActive)
      .slice()
      .sort((a, b) => a.sortOrder - b.sortOrder),
  );

  const sortedDataSources = computed(() =>
    dataSources.value.slice().sort((a, b) => a.sortOrder - b.sortOrder),
  );

  function serviceById(serviceId: string): PublicServiceDto | undefined {
    return services.value.find((item) => item.service === serviceId);
  }

  function isServiceActive(serviceId: string): boolean {
    const entry = serviceById(serviceId);
    return entry ? entry.isActive : false;
  }

  function dataSourceById(
    dataSourceId: string,
  ): PublicDataSourceDto | undefined {
    return dataSources.value.find((item) => item.dataSource === dataSourceId);
  }

  function getCompatibleDataSources(serviceId: string): PublicDataSourceDto[] {
    const allowedIds = compatibilityMap.value[serviceId] ?? [];
    if (allowedIds.length === 0) {
      return [];
    }
    const allowedSet = new Set(allowedIds);
    return sortedDataSources.value.filter(
      (ds) => ds.isActive && allowedSet.has(ds.dataSource),
    );
  }

  async function loadCatalog(force = false): Promise<APIResponse<void>> {
    if (isLoaded.value && !force) {
      return { success: true };
    }

    isLoading.value = true;
    errorMessage.value = null;
    errorType.value = null;

    try {
      // Strictly separate API calls per frontend_architecture.md Section 5.1
      const [servicesRes, dataSourcesRes, compatibilityRes, slotsRes] =
        await Promise.all([
          catalogService.getServices(),
          catalogService.getDataSources(),
          catalogService.getCompatibilityMap(),
          catalogService.getValidSlots(),
        ]);

      if (!servicesRes.success) {
        errorMessage.value = servicesRes.errorMessage;
        errorType.value = servicesRes.type;
        return servicesRes;
      }
      if (!dataSourcesRes.success) {
        errorMessage.value = dataSourcesRes.errorMessage;
        errorType.value = dataSourcesRes.type;
        return dataSourcesRes;
      }
      if (!compatibilityRes.success) {
        errorMessage.value = compatibilityRes.errorMessage;
        errorType.value = compatibilityRes.type;
        return compatibilityRes;
      }
      if (!slotsRes.success) {
        errorMessage.value = slotsRes.errorMessage;
        errorType.value = slotsRes.type;
        return slotsRes;
      }

      services.value = servicesRes.data
        .slice()
        .sort((a, b) => a.sortOrder - b.sortOrder);
      dataSources.value = dataSourcesRes.data
        .slice()
        .sort((a, b) => a.sortOrder - b.sortOrder);
      compatibilityMap.value = { ...compatibilityRes.data };
      validSlots.value = [...slotsRes.data.validSlots];
      isLoaded.value = true;

      return { success: true };
    } finally {
      isLoading.value = false;
    }
  }

  function reset(): void {
    services.value = [];
    dataSources.value = [];
    compatibilityMap.value = {};
    validSlots.value = [];
    isLoaded.value = false;
    isLoading.value = false;
    errorMessage.value = null;
    errorType.value = null;
  }

  return {
    services,
    dataSources,
    compatibilityMap,
    validSlots,
    isLoaded,
    isLoading,
    errorMessage,
    errorType,
    activeServices,
    sortedDataSources,
    serviceById,
    isServiceActive,
    dataSourceById,
    getCompatibleDataSources,
    loadCatalog,
    reset,
  };
});

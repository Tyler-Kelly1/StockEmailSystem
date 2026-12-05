import { computed, ref } from 'vue';
import { defineStore } from 'pinia';
import { digestConfigService } from '@/services/digestConfigService';
import type { APIResponse } from '@/types/api';
import type {
  CreateDigestJobRequest,
  DigestJobDto,
  SelectedServiceDto,
} from '@/types/digest';

export interface StoreNotification {
  message: string;
  color: 'success' | 'error' | 'warning' | 'info';
}

function cloneSelectedServices(
  services: SelectedServiceDto[],
): SelectedServiceDto[] {
  return services
    .slice()
    .sort((a, b) => a.displayOrder - b.displayOrder)
    .map((item, idx) => ({
      service: item.service,
      displayOrder: idx,
      dataSources: [...item.dataSources],
    }));
}

function cloneJob(job: DigestJobDto): DigestJobDto {
  return {
    jobId: job.jobId,
    triggerTimeStamp: job.triggerTimeStamp,
    displayName: job.displayName ?? null,
    isEnabled: job.isEnabled,
    updatedAtUtc: job.updatedAtUtc,
    selectedServices: cloneSelectedServices(job.selectedServices),
  };
}

function normalizeJobForComparison(job: DigestJobDto): string {
  const normalizedServices = job.selectedServices.map((item, idx) => ({
    service: item.service,
    displayOrder: idx,
    dataSources: [...item.dataSources].sort(),
  }));

  return JSON.stringify({
    triggerTimeStamp: job.triggerTimeStamp,
    displayName: (job.displayName ?? '').trim(),
    isEnabled: job.isEnabled,
    selectedServices: normalizedServices,
  });
}

function hasSameServiceSet(
  a: SelectedServiceDto[],
  b: SelectedServiceDto[],
): boolean {
  if (a.length !== b.length) {
    return false;
  }
  const setA = new Set(a.map((item) => item.service));
  for (const item of b) {
    if (!setA.has(item.service)) {
      return false;
    }
  }
  return true;
}

export const useDigestDraftStore = defineStore('digestDraft', () => {
  const jobs = ref<DigestJobDto[]>([]);
  const activeJobId = ref<string | null>(null);
  const draftJob = ref<DigestJobDto | null>(null);
  const isLoading = ref(false);
  const isSaving = ref(false);
  const isReordering = ref(false);
  const errorMessage = ref<string | null>(null);
  const errorType = ref<number | null>(null);
  const notification = ref<StoreNotification | null>(null);

  const persistedActiveJob = computed<DigestJobDto | null>(() => {
    if (!activeJobId.value) {
      return null;
    }
    return jobs.value.find((job) => job.jobId === activeJobId.value) ?? null;
  });

  const isDirty = computed<boolean>(() => {
    if (!draftJob.value || !persistedActiveJob.value) {
      return false;
    }
    return (
      normalizeJobForComparison(draftJob.value) !==
      normalizeJobForComparison(persistedActiveJob.value)
    );
  });

  function setNotification(
    message: string,
    color: StoreNotification['color'],
  ): void {
    notification.value = { message, color };
  }

  function clearNotification(): void {
    notification.value = null;
  }

  function selectJob(jobId: string): void {
    const found = jobs.value.find((job) => job.jobId === jobId);
    if (!found) {
      return;
    }
    activeJobId.value = found.jobId;
    draftJob.value = cloneJob(found);
    errorMessage.value = null;
    errorType.value = null;
  }

  async function loadJobs(): Promise<APIResponse<DigestJobDto[]>> {
    isLoading.value = true;
    errorMessage.value = null;
    errorType.value = null;

    try {
      const res = await digestConfigService.getJobs();
      if (!res.success) {
        errorMessage.value = res.errorMessage;
        errorType.value = res.type;
        return res;
      }

      jobs.value = res.data.map(cloneJob);

      const currentStillExists =
        activeJobId.value !== null &&
        jobs.value.some((j) => j.jobId === activeJobId.value);

      if (currentStillExists && activeJobId.value) {
        selectJob(activeJobId.value);
      } else if (jobs.value.length > 0) {
        selectJob(jobs.value[0].jobId);
      } else {
        activeJobId.value = null;
        draftJob.value = null;
      }

      return res;
    } finally {
      isLoading.value = false;
    }
  }

  async function createJob(
    payload: CreateDigestJobRequest,
  ): Promise<APIResponse<DigestJobDto>> {
    isSaving.value = true;
    errorMessage.value = null;
    errorType.value = null;

    try {
      const res = await digestConfigService.createJob(payload);
      if (!res.success) {
        errorMessage.value = res.errorMessage;
        errorType.value = res.type;
        setNotification(res.errorMessage, 'error');
        return res;
      }

      const cloned = cloneJob(res.data);
      jobs.value = [...jobs.value, cloned];
      selectJob(cloned.jobId);
      setNotification(
        `Created digest schedule for ${cloned.triggerTimeStamp} ET.`,
        'success',
      );
      return res;
    } finally {
      isSaving.value = false;
    }
  }

  async function deleteJob(jobId: string): Promise<APIResponse<void>> {
    isSaving.value = true;
    errorMessage.value = null;
    errorType.value = null;

    try {
      const res = await digestConfigService.deleteJob(jobId);
      if (!res.success) {
        errorMessage.value = res.errorMessage;
        errorType.value = res.type;
        setNotification(res.errorMessage, 'error');
        return res;
      }

      jobs.value = jobs.value.filter((job) => job.jobId !== jobId);
      if (activeJobId.value === jobId) {
        if (jobs.value.length > 0) {
          selectJob(jobs.value[0].jobId);
        } else {
          activeJobId.value = null;
          draftJob.value = null;
        }
      }

      setNotification('Digest schedule deleted.', 'info');
      return res;
    } finally {
      isSaving.value = false;
    }
  }

  function setTimeSlot(slot: string): void {
    if (!draftJob.value) {
      return;
    }
    draftJob.value.triggerTimeStamp = slot;
  }

  function setDisplayName(name: string | null): void {
    if (!draftJob.value) {
      return;
    }
    draftJob.value.displayName = name;
  }

  function setEnabled(enabled: boolean): void {
    if (!draftJob.value) {
      return;
    }
    draftJob.value.isEnabled = enabled;
  }

  function addService(serviceId: string, defaultSources: string[] = []): void {
    if (!draftJob.value) {
      return;
    }
    const alreadyExists = draftJob.value.selectedServices.some(
      (item) => item.service === serviceId,
    );
    if (alreadyExists) {
      return;
    }

    draftJob.value.selectedServices.push({
      service: serviceId,
      displayOrder: draftJob.value.selectedServices.length,
      dataSources: [...defaultSources],
    });
  }

  function removeService(serviceId: string): void {
    if (!draftJob.value) {
      return;
    }
    draftJob.value.selectedServices = draftJob.value.selectedServices
      .filter((item) => item.service !== serviceId)
      .map((item, idx) => ({
        ...item,
        displayOrder: idx,
      }));
  }

  function toggleSource(serviceId: string, dataSourceId: string): void {
    if (!draftJob.value) {
      return;
    }
    const target = draftJob.value.selectedServices.find(
      (item) => item.service === serviceId,
    );
    if (!target) {
      return;
    }

    const exists = target.dataSources.includes(dataSourceId);
    if (exists) {
      target.dataSources = target.dataSources.filter(
        (id) => id !== dataSourceId,
      );
    } else {
      target.dataSources = [...target.dataSources, dataSourceId];
    }
  }

  function setServiceSources(serviceId: string, dataSources: string[]): void {
    if (!draftJob.value) {
      return;
    }
    const target = draftJob.value.selectedServices.find(
      (item) => item.service === serviceId,
    );
    if (!target) {
      return;
    }
    target.dataSources = [...dataSources];
  }

  /**
   * Optimistic UI immediate reorder (PATCH /api/digest/jobs/{jobId}/order).
   * Immediately updates UI order; if the API call fails, rolls back to the
   * exact pre-reorder snapshot and notifies the user.
   */
  async function reorderService(
    fromIndex: number,
    toIndex: number,
  ): Promise<APIResponse<DigestJobDto>> {
    if (!draftJob.value || !persistedActiveJob.value) {
      return {
        success: false,
        errorMessage: 'No active digest job selected.',
        type: 400,
      };
    }

    const list = draftJob.value.selectedServices;
    if (
      fromIndex === toIndex ||
      fromIndex < 0 ||
      toIndex < 0 ||
      fromIndex >= list.length ||
      toIndex >= list.length
    ) {
      return {
        success: true,
        data: cloneJob(draftJob.value),
      };
    }

    // Snapshot before optimistic mutation
    const previousDraftServices = cloneSelectedServices(
      draftJob.value.selectedServices,
    );
    const previousPersistedJob = cloneJob(persistedActiveJob.value);

    // Apply optimistic reorder immediately
    const reordered = cloneSelectedServices(draftJob.value.selectedServices);
    const [moved] = reordered.splice(fromIndex, 1);
    reordered.splice(toIndex, 0, moved);
    const normalizedReordered = reordered.map((item, idx) => ({
      ...item,
      displayOrder: idx,
    }));

    draftJob.value.selectedServices = normalizedReordered;

    // If unsaved services were added/removed in draft, keep order in draft until Confirm
    if (
      !hasSameServiceSet(
        normalizedReordered,
        persistedActiveJob.value.selectedServices,
      )
    ) {
      setNotification(
        'Order updated in draft. Click Confirm to save with your service changes.',
        'info',
      );
      return {
        success: true,
        data: cloneJob(draftJob.value),
      };
    }

    const orderedServices = normalizedReordered.map((item) => item.service);
    const jobId = draftJob.value.jobId;

    // Optimistically reflect new order in persisted job so isDirty doesn't falsely flip
    const jobIndex = jobs.value.findIndex((j) => j.jobId === jobId);
    if (jobIndex !== -1) {
      const persistedByService = new Map(
        jobs.value[jobIndex].selectedServices.map((s) => [s.service, s]),
      );
      jobs.value[jobIndex].selectedServices = orderedServices.map(
        (serviceId, idx) => {
          const existing = persistedByService.get(serviceId);
          return {
            service: serviceId,
            displayOrder: idx,
            dataSources: existing ? [...existing.dataSources] : [],
          };
        },
      );
    }

    isReordering.value = true;
    errorMessage.value = null;
    errorType.value = null;

    try {
      const res = await digestConfigService.reorderJobServices(jobId, {
        orderedServices,
      });

      if (!res.success) {
        // Automatic rollback on failure
        if (draftJob.value && draftJob.value.jobId === jobId) {
          draftJob.value.selectedServices = previousDraftServices;
        }
        if (jobIndex !== -1) {
          jobs.value[jobIndex] = previousPersistedJob;
        }
        errorMessage.value = res.errorMessage;
        errorType.value = res.type;
        setNotification(
          `Could not save service order: ${res.errorMessage}`,
          'error',
        );
        return res;
      }

      if (jobIndex !== -1) {
        jobs.value[jobIndex] = cloneJob(res.data);
      }

      setNotification('Service order saved.', 'success');
      return res;
    } finally {
      isReordering.value = false;
    }
  }

  /**
   * Atomic batch Confirm save (PUT /api/digest/jobs/{jobId}).
   * Per frontend_architecture.md, standard form edits are NEVER rolled back on save errors.
   */
  async function commitConfirm(): Promise<APIResponse<DigestJobDto>> {
    if (!draftJob.value) {
      return {
        success: false,
        errorMessage: 'No active digest job to save.',
        type: 400,
      };
    }

    isSaving.value = true;
    errorMessage.value = null;
    errorType.value = null;

    const currentDraft = draftJob.value;

    try {
      const trimmedDisplayName = (currentDraft.displayName ?? '').trim();
      const res = await digestConfigService.updateJob(currentDraft.jobId, {
        triggerTimeStamp: currentDraft.triggerTimeStamp,
        displayName: trimmedDisplayName.length > 0 ? trimmedDisplayName : null,
        isEnabled: currentDraft.isEnabled,
        selectedServices: currentDraft.selectedServices.map((item, idx) => ({
          service: item.service,
          displayOrder: idx,
          dataSources: [...item.dataSources],
        })),
      });

      if (!res.success) {
        errorMessage.value = res.errorMessage;
        errorType.value = res.type;
        setNotification(res.errorMessage, 'error');
        return res;
      }

      const updated = cloneJob(res.data);
      const index = jobs.value.findIndex((job) => job.jobId === updated.jobId);
      if (index !== -1) {
        jobs.value[index] = updated;
      } else {
        jobs.value.push(updated);
      }
      draftJob.value = cloneJob(updated);
      setNotification('Daily digest configuration saved!', 'success');
      return res;
    } finally {
      isSaving.value = false;
    }
  }

  function discardDraft(): void {
    if (!persistedActiveJob.value) {
      draftJob.value = null;
      return;
    }
    draftJob.value = cloneJob(persistedActiveJob.value);
    errorMessage.value = null;
    errorType.value = null;
  }

  function reset(): void {
    jobs.value = [];
    activeJobId.value = null;
    draftJob.value = null;
    isLoading.value = false;
    isSaving.value = false;
    isReordering.value = false;
    errorMessage.value = null;
    errorType.value = null;
    notification.value = null;
  }

  return {
    jobs,
    activeJobId,
    draftJob,
    persistedActiveJob,
    isDirty,
    isLoading,
    isSaving,
    isReordering,
    errorMessage,
    errorType,
    notification,
    setNotification,
    clearNotification,
    selectJob,
    loadJobs,
    createJob,
    deleteJob,
    setTimeSlot,
    setDisplayName,
    setEnabled,
    addService,
    removeService,
    toggleSource,
    setServiceSources,
    reorderService,
    commitConfirm,
    discardDraft,
    reset,
  };
});

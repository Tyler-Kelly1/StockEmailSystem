<script setup lang="ts">
import { computed } from 'vue';
import { useCatalogStore } from '@/stores/catalogStore';
import { useDigestDraftStore } from '@/stores/digestDraftStore';

const emit = defineEmits<{
  back: [];
  next: [];
}>();

const catalogStore = useCatalogStore();
const digestDraftStore = useDigestDraftStore();

const serviceSourceGroups = computed(() => {
  if (!digestDraftStore.draftJob) {
    return [];
  }

  return digestDraftStore.draftJob.selectedServices.map((selected) => {
    const meta = catalogStore.serviceById(selected.service);
    const isRetired = meta ? !meta.isActive : true;
    const compatibleSources = catalogStore.getCompatibleDataSources(
      selected.service,
    );

    return {
      serviceId: selected.service,
      displayName: meta?.displayName ?? selected.service,
      isRetired,
      selectedSources: selected.dataSources,
      compatibleSources,
    };
  });
});

const hasMissingSources = computed(() =>
  serviceSourceGroups.value.some(
    (group) => !group.isRetired && group.selectedSources.length === 0,
  ),
);
</script>

<template>
  <div class="d-flex flex-column ga-4" data-testid="datasource-selector-panel">
    <div>
      <h2 class="ses-panel-heading text-h6 mb-1">Select Data Sources</h2>
      <p class="ses-panel-subtext text-caption mb-0">
        Choose legal data sources for each selected service. Only sources allowed by the compatibility map are shown.
      </p>
    </div>

    <div
      v-if="serviceSourceGroups.length === 0"
      class="py-6 text-center"
    >
      <p class="ses-panel-subtext text-body-2 mb-0">
        Select at least one service first to configure its data sources.
      </p>
    </div>

    <div v-else class="d-flex flex-column ga-3">
      <v-sheet
        v-for="group in serviceSourceGroups"
        :key="group.serviceId"
        class="pa-4 rounded-lg"
        color="surfaceContainerLowest"
        border
        :data-testid="`source-group-${group.serviceId}`"
      >
        <div class="d-flex flex-wrap align-center justify-space-between ga-2 mb-2">
          <div class="d-flex align-center ga-2">
            <span class="text-subtitle-2 font-weight-bold">
              {{ group.serviceId }}
            </span>
            <span class="text-caption text-medium-emphasis">
              {{ group.displayName }}
            </span>
          </div>
          <v-chip
            v-if="group.isRetired"
            size="x-small"
            color="warning"
            variant="flat"
          >
            Retired
          </v-chip>
          <v-chip
            v-else-if="group.selectedSources.length === 0"
            size="x-small"
            color="error"
            variant="tonal"
          >
            Select at least 1
          </v-chip>
        </div>

        <div
          v-if="group.compatibleSources.length === 0"
          class="text-caption text-medium-emphasis"
        >
          No compatible active data sources available for this service.
        </div>

        <div v-else class="d-flex flex-column ga-1">
          <v-checkbox
            v-for="ds in group.compatibleSources"
            :key="ds.dataSource"
            :model-value="group.selectedSources.includes(ds.dataSource)"
            color="primary"
            density="compact"
            hide-details
            :data-testid="`source-checkbox-${group.serviceId}-${ds.dataSource}`"
            @update:model-value="
              digestDraftStore.toggleSource(group.serviceId, ds.dataSource)
            "
          >
            <template #label>
              <div class="d-flex flex-column py-1">
                <div class="d-flex align-center ga-2">
                  <span class="text-body-2 font-weight-medium">
                    {{ ds.displayName }}
                  </span>
                  <v-chip
                    v-if="ds.badgeLabel"
                    size="x-small"
                    color="secondaryContainer"
                    class="text-onSecondaryContainer"
                  >
                    {{ ds.badgeLabel }}
                  </v-chip>
                </div>
                <span class="text-caption text-medium-emphasis">
                  {{ ds.description }}
                </span>
              </div>
            </template>
          </v-checkbox>
        </div>
      </v-sheet>
    </div>

    <v-alert
      v-if="hasMissingSources"
      type="error"
      variant="tonal"
      density="compact"
    >
      Each active service requires at least one compatible data source before saving.
    </v-alert>

    <div class="d-flex flex-wrap justify-space-between ga-2 mt-2">
      <v-btn
        variant="text"
        color="secondary"
        prepend-icon="mdi-arrow-left"
        @click="emit('back')"
      >
        Select Services
      </v-btn>
      <v-btn
        color="primary"
        variant="flat"
        append-icon="mdi-arrow-right"
        :disabled="hasMissingSources"
        data-testid="to-confirm-step-btn"
        @click="emit('next')"
      >
        Review &amp; Confirm
      </v-btn>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue';
import { useCatalogStore } from '@/stores/catalogStore';
import { useDigestDraftStore } from '@/stores/digestDraftStore';

const emit = defineEmits<{
  back: [];
  next: [];
}>();

const catalogStore = useCatalogStore();
const digestDraftStore = useDigestDraftStore();

const selectedAutocompleteValue = ref<string | null>(null);
const dragFromIndex = ref<number | null>(null);

const selectedServiceIds = computed(
  () =>
    new Set(
      digestDraftStore.draftJob?.selectedServices.map((item) => item.service) ??
        [],
    ),
);

/**
 * Autocomplete options strictly exclude inactive/retired services AND already-selected services.
 * Existing retired services remain visible below with a "Retired" badge so subscribers can remove them.
 */
const autocompleteOptions = computed(() =>
  catalogStore.activeServices
    .filter((item) => !selectedServiceIds.value.has(item.service))
    .map((item) => ({
      title: `${item.service} — ${item.displayName}`,
      value: item.service,
      subtitle: item.description,
      category: item.category,
    })),
);

const selectedEntries = computed(() => {
  if (!digestDraftStore.draftJob) {
    return [];
  }
  return digestDraftStore.draftJob.selectedServices.map((item, index) => {
    const meta = catalogStore.serviceById(item.service);
    const isRetired = meta ? !meta.isActive : true;
    return {
      index,
      service: item.service,
      displayName: meta?.displayName ?? item.service,
      category: meta?.category ?? 'Service',
      dataSourceCount: item.dataSources.length,
      isRetired,
    };
  });
});

function handleAddFromAutocomplete(serviceId: string | null): void {
  if (!serviceId) {
    return;
  }

  // Only allow adding active services
  if (!catalogStore.isServiceActive(serviceId)) {
    selectedAutocompleteValue.value = null;
    return;
  }

  const compatibleDefaultIds = catalogStore
    .getCompatibleDataSources(serviceId)
    .map((ds) => ds.dataSource);

  digestDraftStore.addService(serviceId, compatibleDefaultIds);
  selectedAutocompleteValue.value = null;
}

async function handleMove(fromIndex: number, toIndex: number): Promise<void> {
  await digestDraftStore.reorderService(fromIndex, toIndex);
}

function handleDragStart(index: number): void {
  dragFromIndex.value = index;
}

async function handleDrop(toIndex: number): Promise<void> {
  if (dragFromIndex.value === null) {
    return;
  }
  const from = dragFromIndex.value;
  dragFromIndex.value = null;
  if (from !== toIndex) {
    await digestDraftStore.reorderService(from, toIndex);
  }
}
</script>

<template>
  <div class="d-flex flex-column ga-4" data-testid="service-selector-panel">
    <div>
      <h2 class="ses-panel-heading text-h6 mb-1">Select Services</h2>
      <p class="ses-panel-subtext text-caption mb-0">
        Search active tickers or market feeds to add chips. Reorder items to customize your email layout immediately.
      </p>
    </div>

    <!-- M3 Autocomplete (replaces wireframe gray box with surfaceContainerHighest #E6E0E9) -->
    <v-autocomplete
      v-model="selectedAutocompleteValue"
      :items="autocompleteOptions"
      item-title="title"
      item-value="value"
      label="Search services (e.g., NVDA_TICKER, MSFT_TICKER)"
      placeholder="Type a ticker or service name..."
      prepend-inner-icon="mdi-magnify"
      clearable
      hide-details="auto"
      class="ses-autocomplete-field"
      no-data-text="All active services are already selected"
      data-testid="service-autocomplete"
      @update:model-value="handleAddFromAutocomplete"
    >
      <template #item="{ props: itemProps, item }">
        <v-list-item
          v-bind="itemProps"
          :subtitle="item.raw.subtitle"
        >
          <template #append>
            <v-chip size="x-small" color="secondaryContainer">
              {{ item.raw.category }}
            </v-chip>
          </template>
        </v-list-item>
      </template>
    </v-autocomplete>

    <!-- Selected Service Chips & Immediate Reorder Controls -->
    <div v-if="selectedEntries.length === 0" class="py-6 text-center">
      <p class="ses-panel-subtext text-body-2 mb-0">
        No services selected yet. Search above to add your first chip.
      </p>
    </div>

    <div v-else class="d-flex flex-column ga-2" data-testid="selected-services-list">
      <div class="d-flex align-center justify-space-between">
        <span class="ses-panel-subtext text-caption font-weight-bold">
          Selected Services ({{ selectedEntries.length }})
        </span>
        <span class="ses-panel-subtext text-caption">
          Drag or use arrows to reorder
        </span>
      </div>

      <v-sheet
        v-for="entry in selectedEntries"
        :key="entry.service"
        class="pa-2 px-3 rounded-lg d-flex flex-wrap align-center justify-space-between ga-2"
        color="surfaceContainerLowest"
        border
        draggable="true"
        :data-testid="`selected-service-row-${entry.service}`"
        @dragstart="handleDragStart(entry.index)"
        @dragover.prevent
        @drop.prevent="handleDrop(entry.index)"
      >
        <div class="d-flex flex-wrap align-center ga-2">
          <v-icon
            icon="mdi-drag-vertical"
            size="18"
            color="onSurfaceVariant"
            class="cursor-grab"
          />

          <v-chip
            :class="entry.isRetired ? 'ses-retired-chip' : 'ses-service-chip'"
            closable
            :data-testid="`service-chip-${entry.service}`"
            @click:close="digestDraftStore.removeService(entry.service)"
          >
            {{ entry.service }}
          </v-chip>

          <v-chip
            v-if="entry.isRetired"
            size="x-small"
            color="warning"
            variant="flat"
            prepend-icon="mdi-archive-alert-outline"
            :data-testid="`retired-badge-${entry.service}`"
          >
            Retired
          </v-chip>

          <span class="text-caption text-medium-emphasis">
            {{ entry.displayName }} · {{ entry.dataSourceCount }}
            {{ entry.dataSourceCount === 1 ? 'source' : 'sources' }}
          </span>
        </div>

        <div class="d-flex align-center ga-1">
          <v-btn
            icon="mdi-arrow-up"
            size="x-small"
            variant="text"
            :disabled="entry.index === 0 || digestDraftStore.isReordering"
            :aria-label="`Move ${entry.service} up`"
            :data-testid="`move-up-${entry.service}`"
            @click="handleMove(entry.index, entry.index - 1)"
          />
          <v-btn
            icon="mdi-arrow-down"
            size="x-small"
            variant="text"
            :disabled="
              entry.index === selectedEntries.length - 1 ||
              digestDraftStore.isReordering
            "
            :aria-label="`Move ${entry.service} down`"
            :data-testid="`move-down-${entry.service}`"
            @click="handleMove(entry.index, entry.index + 1)"
          />
        </div>
      </v-sheet>
    </div>

    <v-alert
      v-if="selectedEntries.some((item) => item.isRetired)"
      type="warning"
      variant="tonal"
      density="compact"
      data-testid="retired-services-notice"
    >
      One or more existing services are marked <strong>Retired</strong>. You may remove them using the close icon on their chip; retired services cannot be newly added.
    </v-alert>

    <div class="d-flex flex-wrap justify-space-between ga-2 mt-2">
      <v-btn
        variant="text"
        color="secondary"
        prepend-icon="mdi-arrow-left"
        @click="emit('back')"
      >
        Time Slots
      </v-btn>
      <v-btn
        color="primary"
        variant="flat"
        append-icon="mdi-arrow-right"
        :disabled="selectedEntries.length === 0"
        data-testid="to-sources-step-btn"
        @click="emit('next')"
      >
        Select Data Sources
      </v-btn>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed } from 'vue';
import { useCatalogStore } from '@/stores/catalogStore';
import { useDigestDraftStore } from '@/stores/digestDraftStore';

const emit = defineEmits<{
  back: [];
  saved: [];
}>();

const catalogStore = useCatalogStore();
const digestDraftStore = useDigestDraftStore();

const draft = computed(() => digestDraftStore.draftJob);
const persisted = computed(() => digestDraftStore.persistedActiveJob);

const diffItems = computed(() => {
  if (!draft.value || !persisted.value) {
    return [];
  }

  const changes: string[] = [];

  if (draft.value.triggerTimeStamp !== persisted.value.triggerTimeStamp) {
    changes.push(
      `Time slot: ${persisted.value.triggerTimeStamp} ET → ${draft.value.triggerTimeStamp} ET`,
    );
  }
  const draftDisplayName = (draft.value.displayName ?? '').trim();
  const persistedDisplayName = (persisted.value.displayName ?? '').trim();
  if (draftDisplayName !== persistedDisplayName) {
    changes.push(
      `Schedule name: "${persistedDisplayName || 'Daily Digest'}" → "${draftDisplayName || 'Daily Digest'}"`,
    );
  }
  if (draft.value.isEnabled !== persisted.value.isEnabled) {
    changes.push(
      `Status: ${persisted.value.isEnabled ? 'Enabled' : 'Paused'} → ${draft.value.isEnabled ? 'Enabled' : 'Paused'}`,
    );
  }

  const oldMap = new Map(
    persisted.value.selectedServices.map((s) => [s.service, s]),
  );
  const newMap = new Map(
    draft.value.selectedServices.map((s) => [s.service, s]),
  );

  for (const s of draft.value.selectedServices) {
    if (!oldMap.has(s.service)) {
      changes.push(`Added service: ${s.service} (${s.dataSources.length} source(s))`);
    } else {
      const prev = oldMap.get(s.service)!;
      const oldSorted = [...prev.dataSources].sort().join(',');
      const newSorted = [...s.dataSources].sort().join(',');
      if (oldSorted !== newSorted) {
        changes.push(`Updated sources for ${s.service}`);
      }
    }
  }

  for (const s of persisted.value.selectedServices) {
    if (!newMap.has(s.service)) {
      changes.push(`Removed service: ${s.service}`);
    }
  }

  const oldOrder = persisted.value.selectedServices.map((s) => s.service).join(',');
  const newOrder = draft.value.selectedServices.map((s) => s.service).join(',');
  if (oldOrder !== newOrder && oldMap.size === newMap.size) {
    changes.push('Updated display order of services');
  }

  return changes;
});

const hasInvalidActiveService = computed(() => {
  if (!draft.value) {
    return false;
  }
  return draft.value.selectedServices.some((s) => {
    const isActive = catalogStore.isServiceActive(s.service);
    return isActive && s.dataSources.length === 0;
  });
});

async function handleConfirmSave(): Promise<void> {
  const res = await digestDraftStore.commitConfirm();
  if (res.success) {
    emit('saved');
  }
}
</script>

<template>
  <div class="d-flex flex-column ga-4" data-testid="confirm-panel">
    <div>
      <h2 class="ses-panel-heading text-h6 mb-1">Confirm &amp; Save</h2>
      <p class="ses-panel-subtext text-caption mb-0">
        Review your pending draft changes and commit atomically to your daily digest schedule.
      </p>
    </div>

    <v-sheet
      v-if="draft"
      class="pa-4 rounded-lg"
      color="surfaceContainerLowest"
      border
    >
      <div class="d-flex flex-wrap align-center justify-space-between ga-2 mb-3">
        <div>
          <div class="text-subtitle-1 font-weight-bold">
            {{ (draft.displayName ?? '').trim() || 'Daily Digest' }}
          </div>
          <div class="text-caption text-medium-emphasis">
            Delivers daily at {{ draft.triggerTimeStamp }} ET ·
            {{ draft.isEnabled ? 'Enabled' : 'Paused' }}
          </div>
        </div>
        <v-chip
          size="small"
          :color="digestDraftStore.isDirty ? 'warning' : 'success'"
          variant="tonal"
        >
          {{ digestDraftStore.isDirty ? 'Unsaved Changes' : 'Up to Date' }}
        </v-chip>
      </div>

      <v-divider class="mb-3" />

      <div class="text-caption font-weight-bold mb-2">
        Pending Changes Summary
      </div>
      <ul
        v-if="diffItems.length > 0"
        class="text-body-2 pl-5 mb-3"
        data-testid="confirm-diff-list"
      >
        <li v-for="(item, idx) in diffItems" :key="idx">
          {{ item }}
        </li>
      </ul>
      <p v-else class="text-body-2 text-medium-emphasis mb-3">
        No uncommitted changes in this draft.
      </p>

      <div class="text-caption font-weight-bold mb-2">
        Final Service &amp; Source Configuration ({{ draft.selectedServices.length }})
      </div>
      <div class="d-flex flex-column ga-2">
        <div
          v-for="item in draft.selectedServices"
          :key="item.service"
          class="d-flex flex-wrap align-center justify-space-between ga-2 pa-2 rounded bg-surfaceContainerLow"
        >
          <span class="text-body-2 font-weight-bold">{{ item.service }}</span>
          <div class="d-flex flex-wrap ga-1">
            <v-chip
              v-for="src in item.dataSources"
              :key="src"
              size="x-small"
              color="primaryContainer"
              class="text-onPrimaryContainer"
            >
              {{ catalogStore.dataSourceById(src)?.displayName ?? src }}
            </v-chip>
            <v-chip
              v-if="item.dataSources.length === 0"
              size="x-small"
              color="error"
              variant="tonal"
            >
              No sources selected
            </v-chip>
          </div>
        </div>
      </div>
    </v-sheet>

    <v-alert
      v-if="digestDraftStore.errorMessage"
      type="error"
      variant="tonal"
      density="compact"
      data-testid="confirm-error-alert"
    >
      {{ digestDraftStore.errorMessage }}
    </v-alert>

    <div class="d-flex flex-wrap align-center justify-space-between ga-2 mt-2">
      <v-btn
        variant="text"
        color="secondary"
        prepend-icon="mdi-arrow-left"
        @click="emit('back')"
      >
        Data Sources
      </v-btn>

      <div class="d-flex ga-2">
        <v-btn
          variant="outlined"
          color="secondary"
          :disabled="!digestDraftStore.isDirty || digestDraftStore.isSaving"
          data-testid="discard-draft-btn"
          @click="digestDraftStore.discardDraft()"
        >
          Discard Changes
        </v-btn>
        <v-btn
          color="primary"
          variant="flat"
          prepend-icon="mdi-check-circle-outline"
          :loading="digestDraftStore.isSaving"
          :disabled="
            !draft || !digestDraftStore.isDirty || hasInvalidActiveService
          "
          data-testid="confirm-save-btn"
          @click="handleConfirmSave"
        >
          Confirm &amp; Save
        </v-btn>
      </div>
    </div>
  </div>
</template>

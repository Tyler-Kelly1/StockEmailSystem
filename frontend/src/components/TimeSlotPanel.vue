<script setup lang="ts">
import { computed, ref } from 'vue';
import { useCatalogStore } from '@/stores/catalogStore';
import { useDigestDraftStore } from '@/stores/digestDraftStore';

const emit = defineEmits<{
  next: [];
  requestJobSwitch: [jobId: string];
}>();

const catalogStore = useCatalogStore();
const digestDraftStore = useDigestDraftStore();

const newSlot = ref('08:00');
const newDisplayName = ref('');
const showCreateForm = ref(false);
const deleteDialogJobId = ref<string | null>(null);

const fallbackSlots = Array.from({ length: 48 }, (_, idx) => {
  const hour = String(Math.floor(idx / 2)).padStart(2, '0');
  const minute = idx % 2 === 0 ? '00' : '30';
  return `${hour}:${minute}`;
});

const availableSlots = computed(() =>
  catalogStore.validSlots.length > 0 ? catalogStore.validSlots : fallbackSlots,
);

const slotOptions = computed(() =>
  availableSlots.value.map((slot) => ({
    title: `${slot} ET`,
    value: slot,
  })),
);

function handleSelectJob(jobId: string): void {
  if (jobId === digestDraftStore.activeJobId) {
    return;
  }
  if (digestDraftStore.isDirty) {
    emit('requestJobSwitch', jobId);
    return;
  }
  digestDraftStore.selectJob(jobId);
}

async function handleCreateJob(): Promise<void> {
  const res = await digestDraftStore.createJob({
    triggerTimeStamp: newSlot.value,
    displayName:
      newDisplayName.value.trim() || `Daily Digest (${newSlot.value} ET)`,
    isEnabled: true,
    selectedServices: [],
  });
  if (res.success) {
    newDisplayName.value = '';
    showCreateForm.value = false;
  }
}

async function confirmDeleteJob(): Promise<void> {
  if (!deleteDialogJobId.value) {
    return;
  }
  const targetId = deleteDialogJobId.value;
  deleteDialogJobId.value = null;
  await digestDraftStore.deleteJob(targetId);
}
</script>

<template>
  <div class="d-flex flex-column ga-4" data-testid="time-slot-panel">
    <div class="d-flex flex-wrap align-center justify-space-between ga-2">
      <div>
        <h2 class="ses-panel-heading text-h6 mb-0">Time Slot Manager</h2>
        <p class="ses-panel-subtext text-caption mb-0">
          Manage recurring 30-minute Eastern Time (America/New_York) email schedules.
        </p>
      </div>
      <v-btn
        size="small"
        color="primary"
        variant="flat"
        prepend-icon="mdi-plus"
        data-testid="toggle-create-job-btn"
        @click="showCreateForm = !showCreateForm"
      >
        New Schedule
      </v-btn>
    </div>

    <!-- Create New Job Form -->
    <v-expand-transition>
      <v-sheet
        v-if="showCreateForm"
        class="pa-4 rounded-lg"
        color="surfaceContainerLowest"
        border
      >
        <div class="text-subtitle-2 font-weight-bold mb-3">
          Create New Daily Digest Slot
        </div>
        <v-row dense>
          <v-col cols="12" sm="5">
            <v-select
              v-model="newSlot"
              :items="slotOptions"
              label="ET Time Slot"
              hide-details="auto"
              data-testid="new-job-slot-select"
            />
          </v-col>
          <v-col cols="12" sm="7">
            <v-text-field
              v-model="newDisplayName"
              label="Schedule Name (optional)"
              placeholder="e.g., Morning Market Open"
              hide-details="auto"
              data-testid="new-job-name-input"
            />
          </v-col>
        </v-row>
        <div class="d-flex justify-end ga-2 mt-3">
          <v-btn
            size="small"
            variant="text"
            color="secondary"
            @click="showCreateForm = false"
          >
            Cancel
          </v-btn>
          <v-btn
            size="small"
            color="primary"
            variant="flat"
            :loading="digestDraftStore.isSaving"
            data-testid="create-job-submit-btn"
            @click="handleCreateJob"
          >
            Create Slot
          </v-btn>
        </div>
      </v-sheet>
    </v-expand-transition>

    <!-- Scheduled Jobs List -->
    <div v-if="digestDraftStore.jobs.length === 0" class="py-4 text-center">
      <v-icon icon="mdi-clock-outline" size="36" color="primary" class="mb-2" />
      <p class="ses-panel-subtext text-body-2 mb-2">
        You do not have any daily digest schedules yet.
      </p>
      <v-btn
        color="primary"
        variant="flat"
        size="small"
        prepend-icon="mdi-plus"
        @click="showCreateForm = true"
      >
        Create Your First Schedule
      </v-btn>
    </div>

    <div v-else class="d-flex flex-column ga-2">
      <v-sheet
        v-for="job in digestDraftStore.jobs"
        :key="job.jobId"
        class="pa-3 rounded-lg d-flex align-center justify-space-between ga-2 cursor-pointer"
        :color="
          job.jobId === digestDraftStore.activeJobId
            ? 'primaryContainer'
            : 'surfaceContainerLowest'
        "
        border
        :data-testid="`job-item-${job.jobId}`"
        @click="handleSelectJob(job.jobId)"
      >
        <div class="d-flex align-center ga-3">
          <v-chip
            size="small"
            color="primary"
            variant="flat"
            class="font-weight-bold"
          >
            {{ job.triggerTimeStamp }} ET
          </v-chip>
          <div>
            <div class="text-body-2 font-weight-bold">
              {{ job.displayName || 'Daily Digest' }}
            </div>
            <div class="text-caption opacity-80">
              {{ job.selectedServices.length }}
              {{ job.selectedServices.length === 1 ? 'service' : 'services' }} ·
              {{ job.isEnabled ? 'Enabled' : 'Paused' }}
            </div>
          </div>
        </div>

        <v-btn
          icon="mdi-delete-outline"
          size="x-small"
          variant="text"
          color="error"
          aria-label="Delete schedule"
          :data-testid="`delete-job-btn-${job.jobId}`"
          @click.stop="deleteDialogJobId = job.jobId"
        />
      </v-sheet>
    </div>

    <!-- Active Schedule Draft Controls -->
    <v-sheet
      v-if="digestDraftStore.draftJob"
      class="pa-4 rounded-lg"
      color="surfaceContainerLowest"
      border
    >
      <div class="text-subtitle-2 font-weight-bold mb-3">
        Active Schedule Settings (Draft)
      </div>
      <v-row dense>
        <v-col cols="12" sm="5">
          <v-select
            :model-value="digestDraftStore.draftJob.triggerTimeStamp"
            :items="slotOptions"
            label="Delivery Time (ET)"
            hide-details="auto"
            data-testid="active-slot-select"
            @update:model-value="digestDraftStore.setTimeSlot($event)"
          />
        </v-col>
        <v-col cols="12" sm="7">
          <v-text-field
            :model-value="digestDraftStore.draftJob.displayName ?? ''"
            label="Digest Title"
            hide-details="auto"
            data-testid="active-display-name-input"
            @update:model-value="digestDraftStore.setDisplayName($event)"
          />
        </v-col>
      </v-row>

      <v-switch
        :model-value="digestDraftStore.draftJob.isEnabled"
        color="primary"
        label="Schedule Enabled (deliver daily at selected ET slot)"
        hide-details
        class="mt-2"
        data-testid="active-enabled-switch"
        @update:model-value="digestDraftStore.setEnabled(Boolean($event))"
      />
    </v-sheet>

    <div class="d-flex justify-end mt-2">
      <v-btn
        color="primary"
        variant="flat"
        append-icon="mdi-arrow-right"
        :disabled="!digestDraftStore.draftJob"
        data-testid="to-services-step-btn"
        @click="emit('next')"
      >
        Select Services
      </v-btn>
    </div>

    <!-- Delete Confirmation Dialog -->
    <v-dialog
      :model-value="deleteDialogJobId !== null"
      max-width="420"
      @update:model-value="if (!$event) deleteDialogJobId = null;"
    >
      <v-card class="pa-2">
        <v-card-title class="text-h6">Delete digest schedule?</v-card-title>
        <v-card-text class="text-body-2">
          This permanently removes the schedule and cancels any unsent queued digest for today.
        </v-card-text>
        <v-card-actions class="justify-end ga-2 pa-4 pt-2">
          <v-btn variant="text" color="secondary" @click="deleteDialogJobId = null">
            Cancel
          </v-btn>
          <v-btn
            variant="flat"
            color="error"
            :loading="digestDraftStore.isSaving"
            @click="confirmDeleteJob"
          >
            Delete
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>
  </div>
</template>

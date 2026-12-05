<script setup lang="ts">
import { computed } from 'vue';
import type { DigestJobDto } from '@/types/digest';
import { useCatalogStore } from '@/stores/catalogStore';
import { useAuthStore } from '@/stores/authStore';
import { getDummyBlockContent } from '@/utils/dummyPreviewContent';

const props = defineProps<{
  draftJob: DigestJobDto | null;
}>();

const catalogStore = useCatalogStore();
const authStore = useAuthStore();

const previewBlocks = computed(() => {
  if (!props.draftJob) {
    return [];
  }

  return props.draftJob.selectedServices.map((selected) => {
    const meta = catalogStore.serviceById(selected.service);
    const isRetired = meta ? !meta.isActive : false;
    const dummy = getDummyBlockContent(selected.service, meta?.displayName);
    const sourceBadges = selected.dataSources.map((sourceId) => {
      const ds = catalogStore.dataSourceById(sourceId);
      return {
        id: sourceId,
        label: ds?.badgeLabel || ds?.displayName || sourceId,
      };
    });

    return {
      serviceId: selected.service,
      displayName: meta?.displayName ?? selected.service,
      isRetired,
      sourceBadges,
      dummy,
    };
  });
});

const recipientEmail = computed(
  () => authStore.user?.email ?? 'subscriber@example.com',
);

const subjectLine = computed(() => {
  if (!props.draftJob) {
    return 'Stock Email System — Daily Market Digest';
  }
  const title =
    (props.draftJob.displayName ?? '').trim() || 'Daily Market Digest';
  return `${title} · ${props.draftJob.triggerTimeStamp} ET`;
});
</script>

<template>
  <v-card class="ses-glass-card pa-5 h-100" elevation="0" data-testid="email-preview-card">
    <div class="d-flex align-center justify-space-between mb-3">
      <div>
        <h2 class="text-h5 font-weight-bold text-white mb-0">
          Email Preview
        </h2>
        <p class="ses-brand-subtitle text-caption mb-0">
          Live client-side preview with sample digest copy (no API usage)
        </p>
      </div>
      <v-chip
        v-if="props.draftJob"
        size="small"
        color="primaryContainer"
        class="text-onPrimaryContainer font-weight-bold"
      >
        {{ props.draftJob.triggerTimeStamp }} ET
      </v-chip>
    </div>

    <!-- Inner #FFFFFF digest paper frame for WCAG AA/AAA readability (theme.md Section 4) -->
    <v-sheet class="ses-email-sheet pa-5" elevation="2" data-testid="email-preview-sheet">
      <template v-if="!props.draftJob">
        <div class="text-center py-8">
          <v-icon icon="mdi-email-outline" size="40" class="ses-email-accent mb-2" />
          <p class="text-subtitle-1 font-weight-medium mb-1">
            No Digest Schedule Selected
          </p>
          <p class="ses-email-muted text-body-2 mb-0">
            Create or select a 30-minute ET time slot to preview your daily email.
          </p>
        </div>
      </template>

      <template v-else>
        <!-- Email Header Metadata -->
        <div class="mb-4 pb-3 border-b">
          <div class="d-flex flex-wrap align-center justify-space-between ga-2 mb-1">
            <span class="text-caption ses-email-muted">
              <strong>To:</strong> {{ recipientEmail }}
            </span>
            <v-chip
              size="x-small"
              :color="props.draftJob.isEnabled ? 'success' : 'secondary'"
              variant="tonal"
            >
              {{ props.draftJob.isEnabled ? 'Active Schedule' : 'Paused' }}
            </v-chip>
          </div>
          <div class="text-subtitle-1 font-weight-bold" data-testid="preview-subject">
            {{ subjectLine }}
          </div>
          <div class="text-caption ses-email-muted mt-1">
            Prepared 15 minutes prior · Delivered at {{ props.draftJob.triggerTimeStamp }} America/New_York
          </div>
        </div>

        <!-- Empty Services Notice -->
        <div
          v-if="previewBlocks.length === 0"
          class="text-center py-6"
          data-testid="preview-empty-services"
        >
          <v-icon icon="mdi-playlist-plus" size="36" class="ses-email-accent mb-2" />
          <p class="text-body-1 font-weight-medium mb-1">
            Your digest has no services yet
          </p>
          <p class="ses-email-muted text-body-2 mb-0">
            Use <strong>Select Services</strong> on the left to add tickers or market feeds and watch blocks appear here instantly.
          </p>
        </div>

        <!-- Live Modular Digest Blocks -->
        <div v-else class="d-flex flex-column ga-4">
          <article
            v-for="block in previewBlocks"
            :key="block.serviceId"
            class="ses-email-block pa-4"
            :class="{ 'ses-email-block--retired': block.isRetired }"
            :data-testid="`preview-block-${block.serviceId}`"
          >
            <div class="d-flex flex-wrap align-center justify-space-between ga-2 mb-2">
              <div class="d-flex align-center ga-2">
                <span class="text-subtitle-2 font-weight-bold ses-email-accent">
                  {{ block.serviceId }}
                </span>
                <span class="text-caption ses-email-muted">
                  {{ block.displayName }}
                </span>
              </div>
              <v-chip
                v-if="block.isRetired"
                size="x-small"
                color="warning"
                variant="flat"
              >
                Retired Service
              </v-chip>
            </div>

            <h3 class="text-body-1 font-weight-bold mb-1">
              {{ block.dummy.headline }}
            </h3>
            <p class="text-caption font-weight-medium mb-1">
              {{ block.dummy.priceLine }}
            </p>
            <p class="text-caption ses-email-muted mb-2">
              {{ block.dummy.sentimentLine }}
            </p>
            <p class="text-body-2 mb-2">
              {{ block.dummy.summary }}
            </p>

            <ul class="text-caption ses-email-muted pl-4 mb-3">
              <li v-for="(bullet, idx) in block.dummy.keyTakeaways" :key="idx">
                {{ bullet }}
              </li>
            </ul>

            <div class="d-flex flex-wrap align-center ga-1">
              <span class="text-caption ses-email-muted mr-1">Sources:</span>
              <v-chip
                v-for="source in block.sourceBadges"
                :key="source.id"
                size="x-small"
                color="secondaryContainer"
                class="text-onSecondaryContainer"
              >
                {{ source.label }}
              </v-chip>
              <v-chip
                v-if="block.sourceBadges.length === 0"
                size="x-small"
                color="error"
                variant="tonal"
              >
                No data source selected
              </v-chip>
            </div>
          </article>
        </div>

        <div class="mt-4 pt-3 border-t text-caption ses-email-muted text-center">
          Stock Email System · Sample layout preview — actual market figures are synthesized at delivery time.
        </div>
      </template>
    </v-sheet>
  </v-card>
</template>

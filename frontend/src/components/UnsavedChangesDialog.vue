<script setup lang="ts">
defineProps<{
  modelValue: boolean;
}>();

const emit = defineEmits<{
  'update:modelValue': [value: boolean];
  confirm: [];
  cancel: [];
}>();

function handleCancel(): void {
  emit('update:modelValue', false);
  emit('cancel');
}

function handleConfirm(): void {
  emit('update:modelValue', false);
  emit('confirm');
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="460"
    persistent
    data-testid="unsaved-changes-dialog"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="pa-2">
      <v-card-title class="d-flex align-center ga-2 text-h6">
        <v-icon icon="mdi-alert-outline" color="warning" />
        Discard unsaved changes?
      </v-card-title>
      <v-card-text class="text-body-2">
        You have uncommitted edits in your daily digest configuration. If you leave now, your pending draft changes will be discarded.
      </v-card-text>
      <v-card-actions class="justify-end ga-2 pa-4 pt-2">
        <v-btn
          variant="text"
          color="secondary"
          data-testid="unsaved-stay-btn"
          @click="handleCancel"
        >
          Stay &amp; Keep Editing
        </v-btn>
        <v-btn
          variant="flat"
          color="error"
          data-testid="unsaved-discard-btn"
          @click="handleConfirm"
        >
          Discard &amp; Leave
        </v-btn>
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

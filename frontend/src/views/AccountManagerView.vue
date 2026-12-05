<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { useRouter } from 'vue-router';
import AppShellHeader from '@/components/AppShellHeader.vue';
import { accountService } from '@/services/accountService';
import { useAuthStore } from '@/stores/authStore';
import { useCatalogStore } from '@/stores/catalogStore';
import { useDigestDraftStore } from '@/stores/digestDraftStore';
import type { AccountProfile } from '@/types/account';

const router = useRouter();
const authStore = useAuthStore();
const catalogStore = useCatalogStore();
const digestDraftStore = useDigestDraftStore();

const profile = ref<AccountProfile | null>(null);
const isLoading = ref(false);
const isSavingProfile = ref(false);
const isSavingPassword = ref(false);
const isSavingPlan = ref(false);
const isDeleting = ref(false);

const userName = ref('');
const email = ref('');
const subscriptionPlan = ref('Free');

const currentPassword = ref('');
const newPassword = ref('');
const confirmNewPassword = ref('');

const feedback = ref<{ text: string; color: 'success' | 'error' } | null>(null);
const showDeleteDialog = ref(false);

const subscriptionOptions = [
  {
    value: 'Free',
    title: 'Free Tier',
    description: 'Core ticker summaries on standard 30-minute ET slots.',
  },
  {
    value: 'Pro',
    title: 'Pro Subscriber',
    description: 'Multi-slot daily schedules and priority multi-source synthesis.',
  },
  {
    value: 'Enterprise',
    title: 'Enterprise Desk',
    description: 'Expanded ticker limits and dedicated institutional feeds.',
  },
];

onMounted(async () => {
  isLoading.value = true;
  try {
    const res = await accountService.getAccount();
    if (!res.success) {
      if (res.type === 0 || res.type >= 500) {
        await router.push({ path: '/500', query: { from: '/dashboard/account' } });
        return;
      }
      if (res.type === 401) {
        await router.push('/401');
        return;
      }
      feedback.value = { text: res.errorMessage, color: 'error' };
      return;
    }

    profile.value = res.data;
    userName.value = res.data.userName;
    email.value = res.data.email;
    subscriptionPlan.value = res.data.subscriptionPlan;
  } finally {
    isLoading.value = false;
  }
});

async function handleSaveProfile(): Promise<void> {
  feedback.value = null;
  if (!userName.value.trim() || !email.value.trim()) {
    feedback.value = {
      text: 'Username and email address are required.',
      color: 'error',
    };
    return;
  }

  isSavingProfile.value = true;
  try {
    const res = await accountService.updateProfile({
      userName: userName.value.trim(),
      email: email.value.trim(),
    });

    if (!res.success) {
      feedback.value = { text: res.errorMessage, color: 'error' };
      return;
    }

    profile.value = res.data;
    authStore.setUser({
      uuid: res.data.uuid,
      userName: res.data.userName,
      email: res.data.email,
      subscriptionPlan: res.data.subscriptionPlan,
    });
    feedback.value = { text: 'Profile updated successfully.', color: 'success' };
  } finally {
    isSavingProfile.value = false;
  }
}

async function handleSavePassword(): Promise<void> {
  feedback.value = null;
  if (!currentPassword.value || !newPassword.value) {
    feedback.value = {
      text: 'Please enter your current and new password.',
      color: 'error',
    };
    return;
  }
  if (newPassword.value !== confirmNewPassword.value) {
    feedback.value = { text: 'New passwords do not match.', color: 'error' };
    return;
  }

  isSavingPassword.value = true;
  try {
    const res = await accountService.updatePassword({
      currentPassword: currentPassword.value,
      newPassword: newPassword.value,
    });

    if (!res.success) {
      feedback.value = { text: res.errorMessage, color: 'error' };
      return;
    }

    currentPassword.value = '';
    newPassword.value = '';
    confirmNewPassword.value = '';
    feedback.value = { text: 'Password updated successfully.', color: 'success' };
  } finally {
    isSavingPassword.value = false;
  }
}

async function handleSaveSubscription(): Promise<void> {
  feedback.value = null;
  isSavingPlan.value = true;
  try {
    const res = await accountService.updateSubscription({
      subscriptionPlan: subscriptionPlan.value,
    });

    if (!res.success) {
      feedback.value = { text: res.errorMessage, color: 'error' };
      return;
    }

    profile.value = res.data;
    authStore.setUser({
      uuid: res.data.uuid,
      userName: res.data.userName,
      email: res.data.email,
      subscriptionPlan: res.data.subscriptionPlan,
    });
    feedback.value = {
      text: `Subscription plan updated to ${res.data.subscriptionPlan}.`,
      color: 'success',
    };
  } finally {
    isSavingPlan.value = false;
  }
}

async function handleDeleteAccount(): Promise<void> {
  isDeleting.value = true;
  try {
    const res = await accountService.deleteAccount();
    if (!res.success) {
      showDeleteDialog.value = false;
      feedback.value = { text: res.errorMessage, color: 'error' };
      return;
    }

    authStore.resetAuthState();
    catalogStore.reset();
    digestDraftStore.reset();
    await router.push('/');
  } finally {
    isDeleting.value = false;
  }
}
</script>

<template>
  <div class="ses-brand-canvas d-flex flex-column">
    <AppShellHeader :show-nav="true" />

    <v-container class="py-8 flex-grow-1">
      <div class="d-flex flex-wrap align-center justify-space-between ga-2 mb-6">
        <div>
          <h2 class="ses-brand-title text-h5 mb-1">Account Manager</h2>
          <p class="ses-brand-subtitle text-body-2 mb-0">
            Update your subscriber email, password, or subscription tier.
          </p>
        </div>
        <v-btn to="/dashboard" variant="outlined" color="white" prepend-icon="mdi-arrow-left" size="small">
          Back to Dashboard
        </v-btn>
      </div>

      <v-progress-linear v-if="isLoading" indeterminate color="primaryContainer" class="mb-4" />

      <v-alert
        v-if="feedback"
        :type="feedback.color"
        variant="tonal"
        closable
        class="mb-5 bg-surfaceContainerLowest"
        @click:close="feedback = null"
      >
        {{ feedback.text }}
      </v-alert>

      <v-row class="ga-y-4">
        <!-- Profile Card -->
        <v-col cols="12" md="6">
          <v-card class="pa-5 h-100" color="surfaceContainerLowest">
            <h3 class="text-h6 font-weight-bold mb-4">Profile Details</h3>
            <v-form @submit.prevent="handleSaveProfile">
              <v-text-field
                v-model="userName"
                label="Username"
                prepend-inner-icon="mdi-account-outline"
                class="mb-3"
                data-testid="account-username-input"
              />
              <v-text-field
                v-model="email"
                type="email"
                label="Delivery Email Address"
                prepend-inner-icon="mdi-email-outline"
                class="mb-4"
                data-testid="account-email-input"
              />
              <v-btn
                type="submit"
                color="primary"
                variant="flat"
                :loading="isSavingProfile"
                data-testid="save-profile-btn"
              >
                Save Profile
              </v-btn>
            </v-form>
          </v-card>
        </v-col>

        <!-- Password Card -->
        <v-col cols="12" md="6">
          <v-card class="pa-5 h-100" color="surfaceContainerLowest">
            <h3 class="text-h6 font-weight-bold mb-4">Change Password</h3>
            <v-form @submit.prevent="handleSavePassword">
              <v-text-field
                v-model="currentPassword"
                type="password"
                label="Current Password"
                autocomplete="current-password"
                class="mb-3"
              />
              <v-text-field
                v-model="newPassword"
                type="password"
                label="New Password"
                autocomplete="new-password"
                class="mb-3"
              />
              <v-text-field
                v-model="confirmNewPassword"
                type="password"
                label="Confirm New Password"
                autocomplete="new-password"
                class="mb-4"
              />
              <v-btn
                type="submit"
                color="secondary"
                variant="flat"
                :loading="isSavingPassword"
              >
                Update Password
              </v-btn>
            </v-form>
          </v-card>
        </v-col>

        <!-- Subscription Plan Card -->
        <v-col cols="12">
          <v-card class="pa-5" color="surfaceContainerLowest">
            <h3 class="text-h6 font-weight-bold mb-1">Subscription Plan</h3>
            <p class="text-caption text-medium-emphasis mb-4">
              Choose your subscriber plan tier (billing integration is a placeholder in V3).
            </p>
            <v-radio-group v-model="subscriptionPlan" inline>
              <v-row dense class="w-100">
                <v-col
                  v-for="option in subscriptionOptions"
                  :key="option.value"
                  cols="12"
                  md="4"
                >
                  <v-sheet
                    class="pa-4 rounded-lg cursor-pointer"
                    :color="
                      subscriptionPlan === option.value
                        ? 'primaryContainer'
                        : 'surfaceContainerLow'
                    "
                    border
                    @click="subscriptionPlan = option.value"
                  >
                    <v-radio
                      :value="option.value"
                      :label="option.title"
                      color="primary"
                      hide-details
                    />
                    <p class="text-caption mt-2 mb-0 opacity-80">
                      {{ option.description }}
                    </p>
                  </v-sheet>
                </v-col>
              </v-row>
            </v-radio-group>
            <div class="mt-4">
              <v-btn
                color="primary"
                variant="flat"
                :loading="isSavingPlan"
                @click="handleSaveSubscription"
              >
                Update Subscription Plan
              </v-btn>
            </div>
          </v-card>
        </v-col>

        <!-- Danger Zone -->
        <v-col cols="12">
          <v-card class="pa-5" color="errorContainer">
            <div class="d-flex flex-wrap align-center justify-space-between ga-4">
              <div>
                <h3 class="text-subtitle-1 font-weight-bold text-onErrorContainer mb-1">
                  Delete Account
                </h3>
                <p class="text-body-2 text-onErrorContainer mb-0">
                  Permanently deletes your account, all scheduled ET digest jobs, and cancels any queued emails.
                </p>
              </div>
              <v-btn
                color="error"
                variant="flat"
                prepend-icon="mdi-delete-forever-outline"
                @click="showDeleteDialog = true"
              >
                Delete Account
              </v-btn>
            </div>
          </v-card>
        </v-col>
      </v-row>
    </v-container>

    <v-dialog v-model="showDeleteDialog" max-width="440">
      <v-card class="pa-2">
        <v-card-title class="text-h6">Delete your account permanently?</v-card-title>
        <v-card-text class="text-body-2">
          This action cannot be undone. All your scheduled digest jobs and selections will be deleted immediately.
        </v-card-text>
        <v-card-actions class="justify-end ga-2 pa-4 pt-2">
          <v-btn variant="text" color="secondary" @click="showDeleteDialog = false">
            Cancel
          </v-btn>
          <v-btn
            variant="flat"
            color="error"
            :loading="isDeleting"
            @click="handleDeleteAccount"
          >
            Yes, Delete My Account
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>
  </div>
</template>

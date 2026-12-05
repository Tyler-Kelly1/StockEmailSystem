import { computed, ref } from 'vue';
import { defineStore } from 'pinia';
import { authService } from '@/services/authService';
import type { APIResponse } from '@/types/api';
import type { AuthUser, LoginRequest, RegisterRequest } from '@/types/auth';

export const useAuthStore = defineStore('auth', () => {
  const user = ref<AuthUser | null>(null);
  const isInitialized = ref(false);
  const initErrorType = ref<number | null>(null);
  const initErrorMessage = ref<string | null>(null);
  const isLoading = ref(false);

  let inFlightInit: Promise<APIResponse<AuthUser>> | null = null;

  const isAuthenticated = computed(() => user.value !== null);

  async function initAuth(): Promise<APIResponse<AuthUser>> {
    if (isInitialized.value && user.value) {
      return { success: true, data: user.value };
    }

    if (inFlightInit) {
      return inFlightInit;
    }

    isLoading.value = true;
    inFlightInit = authService
      .getMe()
      .then((res) => {
        isInitialized.value = true;
        if (res.success) {
          user.value = res.data;
          initErrorType.value = null;
          initErrorMessage.value = null;
        } else {
          user.value = null;
          initErrorType.value = res.type;
          initErrorMessage.value = res.errorMessage;
        }
        return res;
      })
      .finally(() => {
        isLoading.value = false;
        inFlightInit = null;
      });

    return inFlightInit;
  }

  function resetAuthState(): void {
    user.value = null;
    isInitialized.value = false;
    initErrorType.value = null;
    initErrorMessage.value = null;
    inFlightInit = null;
  }

  function setUser(nextUser: AuthUser | null): void {
    user.value = nextUser;
    if (nextUser) {
      isInitialized.value = true;
      initErrorType.value = null;
      initErrorMessage.value = null;
    }
  }

  async function login(payload: LoginRequest): Promise<APIResponse<AuthUser>> {
    isLoading.value = true;
    try {
      const res = await authService.login(payload);
      if (res.success) {
        user.value = res.data;
        isInitialized.value = true;
        initErrorType.value = null;
        initErrorMessage.value = null;
      }
      return res;
    } finally {
      isLoading.value = false;
    }
  }

  async function register(
    payload: RegisterRequest,
  ): Promise<APIResponse<AuthUser>> {
    isLoading.value = true;
    try {
      const res = await authService.register(payload);
      if (res.success) {
        user.value = res.data;
        isInitialized.value = true;
        initErrorType.value = null;
        initErrorMessage.value = null;
      }
      return res;
    } finally {
      isLoading.value = false;
    }
  }

  async function logout(): Promise<APIResponse<void>> {
    isLoading.value = true;
    try {
      const res = await authService.logout();
      resetAuthState();
      return res;
    } finally {
      isLoading.value = false;
    }
  }

  return {
    user,
    isInitialized,
    initErrorType,
    initErrorMessage,
    isLoading,
    isAuthenticated,
    initAuth,
    resetAuthState,
    setUser,
    login,
    register,
    logout,
  };
});

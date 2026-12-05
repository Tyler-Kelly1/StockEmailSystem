import {
  createRouter,
  createWebHistory,
  type Router,
  type RouterHistory,
} from 'vue-router';
import { useAuthStore } from '@/stores/authStore';

import HeroView from '@/views/HeroView.vue';
import LoginView from '@/views/LoginView.vue';
import SignUpView from '@/views/SignUpView.vue';
import DashboardView from '@/views/DashboardView.vue';
import ConfigureDigestView from '@/views/ConfigureDigestView.vue';
import AccountManagerView from '@/views/AccountManagerView.vue';
import EmailHistoryView from '@/views/EmailHistoryView.vue';
import UnauthorizedView from '@/views/UnauthorizedView.vue';
import ServerErrorView from '@/views/ServerErrorView.vue';

/**
 * Public and error routes that explicitly bypass the GET /api/auth/me boot gate
 * to prevent infinite redirect loops (frontend_architecture.md Section 3.3).
 */
export const AUTH_GUARD_BYPASS_ROUTES: ReadonlySet<string> = new Set([
  '/',
  '/login',
  '/signup',
  '/401',
  '/500',
]);

export function createAppRouter(history?: RouterHistory): Router {
  const router = createRouter({
    history: history ?? createWebHistory(),
    routes: [
      {
        path: '/',
        name: 'hero',
        component: HeroView,
        meta: { public: true },
      },
      {
        path: '/login',
        name: 'login',
        component: LoginView,
        meta: { public: true },
      },
      {
        path: '/signup',
        name: 'signup',
        component: SignUpView,
        meta: { public: true },
      },
      {
        path: '/dashboard',
        name: 'dashboard',
        component: DashboardView,
        meta: { requiresAuth: true },
      },
      {
        path: '/dashboard/digest',
        name: 'configure-digest',
        component: ConfigureDigestView,
        meta: { requiresAuth: true },
      },
      {
        path: '/dashboard/account',
        name: 'account-manager',
        component: AccountManagerView,
        meta: { requiresAuth: true },
      },
      {
        path: '/dashboard/history',
        name: 'email-history',
        component: EmailHistoryView,
        meta: { requiresAuth: true },
      },
      {
        path: '/401',
        name: 'unauthorized',
        component: UnauthorizedView,
        meta: { public: true, isErrorRoute: true },
      },
      {
        path: '/500',
        name: 'server-error',
        component: ServerErrorView,
        meta: { public: true, isErrorRoute: true },
      },
      {
        path: '/:pathMatch(.*)*',
        redirect: '/',
      },
    ],
  });

  router.beforeEach(async (to) => {
    if (AUTH_GUARD_BYPASS_ROUTES.has(to.path)) {
      return true;
    }

    const authStore = useAuthStore();

    if (!authStore.isInitialized) {
      await authStore.initAuth();
    }

    if (authStore.user) {
      return true;
    }

    // 500 or network failure (type === 0) MUST route to /500, NEVER /login
    if (
      authStore.initErrorType === 0 ||
      (authStore.initErrorType !== null && authStore.initErrorType >= 500)
    ) {
      return {
        path: '/500',
        query: { from: to.fullPath },
      };
    }

    return {
      path: '/login',
      query: { redirect: to.fullPath },
    };
  });

  return router;
}

const router = createAppRouter();

export default router;

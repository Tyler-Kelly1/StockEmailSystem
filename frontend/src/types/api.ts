export type APIResponse<T = void> =
  | (T extends void ? { success: true } : { success: true; data: T })
  | { success: false; errorMessage: string; type: number };

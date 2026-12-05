export interface AccountProfile {
  uuid: string;
  userName: string;
  email: string;
  subscriptionPlan: string;
  createdAtUtc: string;
}

export interface UpdateProfileRequest {
  userName: string;
  email: string;
}

export interface UpdatePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

export interface UpdateSubscriptionRequest {
  subscriptionPlan: string;
}

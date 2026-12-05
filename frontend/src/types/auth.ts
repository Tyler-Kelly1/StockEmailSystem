export interface AuthUser {
  uuid: string;
  userName: string;
  email: string;
  subscriptionPlan: string;
}

export interface LoginRequest {
  emailOrUserName: string;
  password: string;
}

export interface RegisterRequest {
  userName: string;
  email: string;
  password: string;
}

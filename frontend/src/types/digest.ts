export interface SelectedServiceDto {
  service: string;
  displayOrder: number;
  dataSources: string[];
}

export interface DigestJobDto {
  jobId: string;
  triggerTimeStamp: string;
  displayName: string | null;
  isEnabled: boolean;
  updatedAtUtc: string;
  selectedServices: SelectedServiceDto[];
}

export interface CreateDigestJobRequest {
  triggerTimeStamp: string;
  displayName?: string | null;
  isEnabled?: boolean;
  selectedServices?: SelectedServiceDto[];
}

export interface UpdateDigestJobRequest {
  triggerTimeStamp: string;
  displayName?: string | null;
  isEnabled: boolean;
  selectedServices: SelectedServiceDto[];
}

export interface ReorderServicesRequest {
  orderedServices: string[];
}

export interface EmailHistoryItemDto {
  queueId: string;
  jobId: string;
  etDate: string;
  timeSlot: string;
  subject: string;
  serviceCount: number;
  isDegraded: boolean;
  status: string;
  sentAtUtc: string | null;
}

export interface EmailHistoryStatsDto {
  totalSent: number;
  lastSentAtUtc: string | null;
}

export interface EmailHistoryResponse {
  items: EmailHistoryItemDto[];
  stats: EmailHistoryStatsDto;
}

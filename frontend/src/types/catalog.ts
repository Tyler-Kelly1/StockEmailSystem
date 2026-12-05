export interface PublicServiceDto {
  service: string;
  displayName: string;
  description: string;
  category: string;
  sortOrder: number;
  isActive: boolean;
}

export interface PublicDataSourceDto {
  dataSource: string;
  displayName: string;
  description: string;
  badgeLabel: string;
  sortOrder: number;
  isActive: boolean;
}

export type CompatibilityMap = Record<string, string[]>;

export interface ValidSlotsResponse {
  validSlots: string[];
}

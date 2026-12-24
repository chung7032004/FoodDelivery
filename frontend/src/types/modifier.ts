export type ModifierSelectionType = 0 | 1; // 0: Single, 1: Multiple

export interface ModifierOptionDto {
  id: string;
  modifierGroupId: string;
  name: string;
  priceDelta: number;
  costDelta?: number | null;
  isAvailable: boolean;
  displayOrder: number;
}

export interface ModifierGroupDto {
  id: string;
  restaurantId: string;
  name: string;
  description?: string | null;
  selectionType: ModifierSelectionType;
  isRequired: boolean;
  minSelect: number;
  maxSelect: number;
  displayOrder: number;
  isActive: boolean;
  options: ModifierOptionDto[];
  assignedProductIds?: string[];
}

export interface SelectedModifierSnapshot {
  modifierOptionId?: string | null;
  groupName: string;
  optionName: string;
  priceDelta: number;
  costDelta?: number | null;
}

export interface UpsertModifierOptionRequest {
  id?: string;
  name: string;
  priceDelta: number;
  costDelta?: number | null;
  isAvailable: boolean;
  displayOrder: number;
}

export interface SaveModifierGroupRequest {
  name: string;
  description?: string | null;
  selectionType: ModifierSelectionType;
  isRequired: boolean;
  minSelect: number;
  maxSelect: number;
  displayOrder: number;
  isActive: boolean;
  options: UpsertModifierOptionRequest[];
}

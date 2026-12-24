import { api } from "./api";
import type {
  ApiResult,
  ModifierGroupDto,
  ModifierOptionDto,
  SaveModifierGroupRequest,
} from "@/types";

export const modifierService = {
  getForProduct: async (productId: string): Promise<ApiResult<ModifierGroupDto[]>> => {
    const { data } = await api.get<ApiResult<ModifierGroupDto[]>>(`/modifiers/product/${productId}`);
    return data;
  },

  getRestaurantGroups: async (): Promise<ApiResult<ModifierGroupDto[]>> => {
    const { data } = await api.get<ApiResult<ModifierGroupDto[]>>("/modifiers/restaurant");
    return data;
  },

  createGroup: async (request: SaveModifierGroupRequest): Promise<ApiResult<ModifierGroupDto>> => {
    const { data } = await api.post<ApiResult<ModifierGroupDto>>("/modifiers/groups", request);
    return data;
  },

  updateGroup: async (
    groupId: string,
    request: SaveModifierGroupRequest,
  ): Promise<ApiResult<ModifierGroupDto>> => {
    const { data } = await api.put<ApiResult<ModifierGroupDto>>(`/modifiers/groups/${groupId}`, request);
    return data;
  },

  deleteGroup: async (groupId: string): Promise<ApiResult<null>> => {
    const { data } = await api.delete<ApiResult<null>>(`/modifiers/groups/${groupId}`);
    return data;
  },

  toggleOption: async (optionId: string): Promise<ApiResult<ModifierOptionDto>> => {
    const { data } = await api.patch<ApiResult<ModifierOptionDto>>(`/modifiers/options/${optionId}/toggle`);
    return data;
  },

  assignProducts: async (
    groupId: string,
    productIds: string[],
  ): Promise<ApiResult<ModifierGroupDto>> => {
    const { data } = await api.put<ApiResult<ModifierGroupDto>>(
      `/modifiers/groups/${groupId}/products`,
      { productIds },
    );
    return data;
  },
};

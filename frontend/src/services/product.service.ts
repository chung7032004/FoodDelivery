import { ApiResult } from "@/types";
import { PagedResponse } from "@/types/common";
import {
    ProductDetailResponseDto,
    ProductQueryParams,
    ProductResponseDto,
    ProductSearchSuggestionDto,
} from "@/types/product";
import { api } from "./api";

export interface ProductBulkImportResponse {
    importedCount: number;
    createdCategoryCount: number;
}

export const productService = {
    getAll : async (params : ProductQueryParams) : Promise<ApiResult<PagedResponse<ProductResponseDto>>> =>{
        const {data} = await api.get<ApiResult<PagedResponse<ProductResponseDto>>>("/products", {
            params: {
                categoryId: params.categoryId,
                restaurantId: params.restaurantId,
                q: params.searchQuery,
                minPrice: params.minPrice,
                maxPrice: params.maxPrice,
                onlyAvailable: params.onlyAvailable || undefined,
                sortBy: params.sortBy,
                page: params.page,
                pageSize: params.pageSize,
            },
        });
        return data;
    },
    getSuggestions : async (query: string, limit = 6) : Promise<ApiResult<ProductSearchSuggestionDto[]>> => {
        const { data } = await api.get<ApiResult<ProductSearchSuggestionDto[]>>("/products/suggestions", {
            params: { q: query, limit },
        });
        return data;
    },
    getDetailById : async (id : string ) : Promise<ApiResult<ProductDetailResponseDto>> =>{
        const {data} = await api.get<ApiResult<ProductDetailResponseDto>>('/products/' + id);
        return data ;
    },
    getCostPrice: async (id: string): Promise<ApiResult<number | null>> => {
        const { data } = await api.get<ApiResult<number | null>>(`/products/${id}/cost-price`);
        return data;
    },
    create: (payload: FormData) => api.post('/products', payload, { headers: { 'Content-Type': 'multipart/form-data' } }),
    downloadImportTemplate: () => api.get<Blob>('/products/import-template', { responseType: 'blob' }),
    bulkImport: (payload: FormData) => api.post('/products/bulk-import', payload, {
        headers: { 'Content-Type': 'multipart/form-data' },
        timeout: 120000,
    }),
    update: (id: string, payload: FormData) => api.put(`/products/${id}`, payload, { headers: { 'Content-Type': 'multipart/form-data' } }),
    toggle: (id: string) => api.patch(`/products/${id}/toggle`),
    remove: (id: string) => api.delete(`/products/${id}`),
}
import apiClient, { UPLOAD_TIMEOUT_MS } from './apiClient'

import type {
    ProductDto,
    ProductListDto,
    GetProductsParams,
    CreateProductRequest,
    UpdateProductRequest,
    UpdateComboRequest,
    ComboDto,
} from '../../features/products/types/product.types'

import type { PaginationResponse } from '../../types/pagination.types'
import type { ProductOptionRequest } from '../../features/products/types/product.types'

const appendProductOptions = (
    formData: FormData,
    options?: ProductOptionRequest[],
) => {
    options?.forEach((option, index) => {
        formData.append(`Options[${index}].Name`, option.name)
        formData.append(`Options[${index}].Type`, String(option.type))
        formData.append(
            `Options[${index}].AdditionalPrice`,
            String(option.additionalPrice),
        )
    })
}
const productApi = {
    getProducts: async (
        params: GetProductsParams = {},
    ): Promise<PaginationResponse<ProductListDto>> => {
        const response = await apiClient.get<PaginationResponse<ProductListDto>>(
            '/products',
            {
                params: {
                    page: 1,
                    pageSize: 100,
                    isActive: true,
                    ...params,
                },
            },
        )

        return response.data
    },

    /** Saves what a combo holds; empty lists make it an ordinary product again. */
    updateCombo: async (id: string, request: UpdateComboRequest): Promise<ComboDto> => {
        const response = await apiClient.put<ComboDto>(`/products/${id}/combo`, request)
        return response.data
    },

    getProductById: async (id: string): Promise<ProductDto> => {
        const response = await apiClient.get<ProductDto>(`/products/${id}`)
        return response.data
    },

    createProduct: async (
        request: CreateProductRequest,
    ): Promise<ProductDto> => {
        const formData = new FormData()

        formData.append('categoryId', request.categoryId)
        formData.append('name', request.name)
        formData.append('price', String(request.price))
        formData.append('unitCost', String(request.unitCost))
        formData.append('sendToKitchen', String(request.sendToKitchen))
        formData.append('unit', String(request.unit))
        formData.append('quickAmounts', request.quickAmounts)

        if (request.image) {
            formData.append('image', request.image)
        }

        appendProductOptions(formData, request.options)
        const response = await apiClient.post<ProductDto>(
            '/products',
            formData,
            {
                headers: {
                    'Content-Type': 'multipart/form-data',
                },
                // A 5 MB photo over restaurant Wi-Fi can take longer than the default 15 s.
                timeout: UPLOAD_TIMEOUT_MS,
            },
        )

        return response.data
    },

    updateProduct: async (
        id: string,
        request: UpdateProductRequest,
    ): Promise<ProductDto> => {
        const formData = new FormData()

        formData.append('categoryId', request.categoryId)
        formData.append('name', request.name)
        formData.append('price', String(request.price))
        formData.append('unitCost', String(request.unitCost))
        formData.append('sendToKitchen', String(request.sendToKitchen))
        formData.append('unit', String(request.unit))
        formData.append('quickAmounts', request.quickAmounts)
        formData.append('removeImage', String(request.removeImage))
        formData.append('replaceOptions', 'true')
        
        appendProductOptions(formData, request.options)
        if (request.image) {
            formData.append('image', request.image)
        }

        const response = await apiClient.put<ProductDto>(
            `/products/${id}`,
            formData,
            {
                headers: {
                    'Content-Type': 'multipart/form-data',
                },
                // A 5 MB photo over restaurant Wi-Fi can take longer than the default 15 s.
                timeout: UPLOAD_TIMEOUT_MS,
            },
        )

        return response.data
    },

    deactivateProduct: async (id: string): Promise<void> => {
        await apiClient.put(`/products/${id}/deactivate`)
    },

    reactivateProduct: async (id: string): Promise<void> => {
        await apiClient.put(`/products/${id}/reactivate`)
    },
}

export default productApi
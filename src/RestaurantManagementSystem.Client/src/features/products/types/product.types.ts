import type { PaginationResponse } from '../../../types/pagination.types'

export const ProductOptionType = {
    Remove: 1,
    Extra: 2,
} as const

export type ProductOptionType =
    (typeof ProductOptionType)[keyof typeof ProductOptionType]

export interface ProductOptionDto {
    id: string
    name: string
    type: ProductOptionType
    additionalPrice: number
}

export interface ProductOptionRequest {
    name: string
    type: ProductOptionType
    additionalPrice: number
}

export interface ProductListDto {
    id: string
    categoryId: string
    categoryName: string
    name: string
    price: number
    sendToKitchen: boolean
    isActive: boolean
    imageUrl: string | null
    createdAtUtc: string
    updatedAtUtc: string | null
    /** SalesUnit: 0 piece, 1 kg, 2 g, 3 litre, 4 portion, 5 box. */
    unit: number
    /** One-tap amounts offered at the till, e.g. [1, 5, 10, 25]. */
    quickAmounts: number[] | null
    /** Sold at its own price and holds other products (see ComboDto). */
    isCombo: boolean
}

export interface ComboItemDto {
    id: string
    productId: string
    productName: string
    quantity: number
    unit: number
    isAvailable: boolean
}

export interface ComboChoiceDto extends ComboItemDto {
    extraPrice: number
}

export interface ComboGroupDto {
    id: string
    name: string
    minChoices: number
    maxChoices: number
    choices: ComboChoiceDto[]
}

export interface ComboDto {
    items: ComboItemDto[]
    groups: ComboGroupDto[]
    /** Managers only (0 for staff): fixed items plus the cheapest required choices. */
    baseCost: number
}

export interface ProductDto extends ProductListDto {
    unitCost: number
    options: ProductOptionDto[]
    combo: ComboDto | null
}

export interface UpdateComboRequest {
    items: { productId: string; quantity: number }[]
    groups: {
        name: string
        minChoices: number
        maxChoices: number
        choices: { productId: string; quantity: number; extraPrice: number }[]
    }[]
}

export interface GetProductsParams {
    page?: number
    pageSize?: number
    search?: string
    categoryId?: string
    isActive?: boolean
    sendToKitchen?: boolean
}

export interface CreateProductRequest {
    categoryId: string
    name: string
    price: number
    unitCost: number
    sendToKitchen: boolean
    image?: File | null
    options?: ProductOptionRequest[]
    unit: number
    /** Comma-separated, e.g. "1, 5, 10, 25". */
    quickAmounts: string
}

export interface UpdateProductRequest {
    categoryId: string
    name: string
    price: number
    unitCost: number
    sendToKitchen: boolean
    image?: File | null
    removeImage: boolean
    options?: ProductOptionRequest[]
    replaceOptions: boolean
    unit: number
    quickAmounts: string
}

export type ProductsResponse = PaginationResponse<ProductListDto>
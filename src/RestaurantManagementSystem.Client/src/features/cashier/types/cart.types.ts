
export interface CartItemOption {
    productOptionId: string
    name: string
    type: number
    additionalPrice: number
}

export interface CartItemAvailableOption {
    id: string
    name: string
    type: number
    additionalPrice: number
}

/** A product inside a combo line: always included (choiceId null) or picked in a group. */
export interface CartComboPart {
    choiceId: string | null
    name: string
    groupName: string | null
    extraPrice: number
    quantity: number
    unit: number
}

export interface CartItem {
    id: string
    productId: string
    name: string
    basePrice: number
    price: number
    sendToKitchen: boolean
    quantity: number
    options: CartItemOption[]
    availableOptions: CartItemAvailableOption[]
    /** Free-text request for this line ("sauce separately"). */
    note: string
    /** SalesUnit of the product; decimals allowed for kg, g and litres. */
    unit: number
    quickAmounts: number[]
    /** Combo lines only: what the combo holds and the upgrades picked (empty otherwise). */
    comboParts: CartComboPart[]
    /** Sum of the combo upgrades; part of price, with the options. */
    comboExtra: number
}

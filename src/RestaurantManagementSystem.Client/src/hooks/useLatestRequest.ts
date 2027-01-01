import { useCallback, useRef } from 'react'

/**
 * Lets a loader ignore answers that arrive after a newer request was started, so a slow
 * earlier response (old search text, previous tab) can never overwrite newer data.
 *
 * const beginRequest = useLatestRequest()
 * const isCurrent = beginRequest()  // at the start of the loader
 * if (!isCurrent()) return          // after each await
 */
export function useLatestRequest(): () => () => boolean {
    const latest = useRef(0)

    return useCallback(() => {
        const id = ++latest.current
        return () => id === latest.current
    }, [])
}

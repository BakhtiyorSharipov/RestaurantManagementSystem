import { useEffect } from 'react'

/**
 * Runs an async loader whenever it changes (that is, when its inputs change).
 *
 * The loader starts right after the effect instead of inside it, so its "loading" state
 * does not trigger a second render during the effect, and React's development double-run
 * of effects does not send the request twice.
 */
export function useLoadEffect(load: () => unknown): void {
    useEffect(() => {
        const timer = window.setTimeout(() => {
            void load()
        }, 0)

        return () => window.clearTimeout(timer)
    }, [load])
}


let audioContext: AudioContext | null = null


const SOUND_PREFERENCE_KEY = 'notificationSoundEnabled'

export function getNotificationSoundPreference(): boolean {
    return localStorage.getItem(SOUND_PREFERENCE_KEY) === 'true'
}

export function saveNotificationSoundPreference(enabled: boolean): void {
    localStorage.setItem(SOUND_PREFERENCE_KEY, String(enabled))
}

export async function enableNotificationSound(): Promise<void> {
    if (!audioContext) {
        audioContext = new AudioContext()
    }

    if (audioContext.state !== 'running') {
        await audioContext.resume()
    }
}

function playTone(
    frequency: number,
    startTime: number,
    duration: number,
    volume = 0.5,
): void {
    if (!audioContext) return

    const oscillator = audioContext.createOscillator()
    const gain = audioContext.createGain()

    oscillator.type = 'triangle'
    oscillator.frequency.setValueAtTime(frequency, startTime)

    gain.gain.setValueAtTime(0.0001, startTime)
    gain.gain.exponentialRampToValueAtTime(
        volume,
        startTime + 0.025,
    )
    gain.gain.exponentialRampToValueAtTime(
        0.0001,
        startTime + duration,
    )

    oscillator.connect(gain)
    gain.connect(audioContext.destination)

    oscillator.start(startTime)
    oscillator.stop(startTime + duration + 0.03)
}

export async function playNotificationSound(
    type: 'new-order' | 'order-ready' = 'new-order',
): Promise<void> {
    if (!audioContext) return

    try {
        if (audioContext.state !== 'running') {
            await audioContext.resume()
        }

        const now = audioContext.currentTime + 0.05

        if (type === 'new-order') {
            // Attention alert: three ascending notes
            playTone(784, now, 0.3, 0.85)
            playTone(988, now + 0.25, 0.3, 0.85)
            playTone(1174, now + 0.5, 0.5, 0.85)
        } else {
            // Order ready: two confirmation notes
            playTone(1174, now, 0.3, 0.85)
            playTone(1568, now + 0.3, 0.5, 0.85)
        }
    } catch (error) {
        console.error('Notification sound failed:', error)
    }
}

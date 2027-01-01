
import i18n from 'i18next'
import { initReactI18next } from 'react-i18next'

import tg from './locales/tg.json'
import ru from './locales/ru.json'
import en from './locales/en.json'

const LANGUAGE_KEY = 'language'
const SUPPORTED = ['tg', 'ru', 'en']

// Each device remembers its own language across reloads.
function savedLanguage(): string {
    try {
        const value = localStorage.getItem(LANGUAGE_KEY)
        return value && SUPPORTED.includes(value) ? value : 'tg'
    } catch {
        return 'tg'
    }
}

i18n.on('languageChanged', (language) => {
    try {
        localStorage.setItem(LANGUAGE_KEY, language)
    } catch {
        // Private browsing: the choice lasts until reload.
    }

    document.documentElement.lang = language
})

i18n
    .use(initReactI18next)
    .init({
        resources: {
            tg: { translation: tg },
            ru: { translation: ru },
            en: { translation: en },
        },
        lng: savedLanguage(),
        fallbackLng: 'tg',
        interpolation: {
            escapeValue: false,
        },
    })

export default i18n

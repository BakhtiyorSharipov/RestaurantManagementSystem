
import i18n from 'i18next'
import { initReactI18next } from 'react-i18next'

import tg from './locales/tg.json'
import ru from './locales/ru.json'
import en from './locales/en.json'

i18n
    .use(initReactI18next)
    .init({
        resources: {
            tg: { translation: tg },
            ru: { translation: ru },
            en: { translation: en },
        },
        lng: 'tg',
        fallbackLng: 'tg',
        interpolation: {
            escapeValue: false,
        },
    })

export default i18n

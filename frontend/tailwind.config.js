/** @type {import('tailwindcss').Config} */
export default {
  darkMode: 'class',
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      fontFamily: {
        mono: ['ui-monospace', 'SFMono-Regular', 'Menlo', 'Consolas', 'monospace'],
      },
      colors: {
        bg:     'rgb(12 14 20)',
        panel:  'rgb(20 24 32)',
        panel2: 'rgb(28 32 42)',
        ink:    'rgb(225 230 240)',
        mute:   'rgb(140 150 165)',
        line:   'rgb(40 46 58)',
        accent: 'rgb(110 170 255)',
        good:   'rgb(120 220 160)',
        warn:   'rgb(255 195 90)',
        bad:    'rgb(255 110 110)',
      },
    },
  },
  plugins: [],
}

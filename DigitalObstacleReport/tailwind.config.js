// Tailwind-konfigurasjon. Kjør `npm run build:css` etter endringer i views eller skript.
// Tailwind tar kun med klasser den finner som hele navn i filene under `content`,
// så klassenavn må ikke settes sammen dynamisk (f.eks. "text-" + farge).
/** @type {import('tailwindcss').Config} */
module.exports = {
  content: [
    './Views/**/*.cshtml',
    './Areas/**/*.cshtml',
    './wwwroot/js/**/*.js',
  ],
  theme: {
    extend: {
      container: {
        center: true,
        padding: { DEFAULT: '1rem', md: '1.5rem' },
      },
    },
  },
  plugins: [],
};

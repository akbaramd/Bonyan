/** @type {import('tailwindcss').Config} */

const withMT = require("@material-tailwind/html/utils/withMT")

module.exports = withMT({
  content: ['./{Components,Bases,Feedback,Shell,Styles}/**/*.{razor,html,scss}', './*.razor'],
  theme: {
    extend: {},
  },
  plugins: [],
});
import tailwindcss from '@tailwindcss/postcss';
import oklabFunction from '@csstools/postcss-oklab-function';
import unwrapLayers from './postcss-unwrap-layers.js';
import zeroMissingHue from './postcss-zero-missing-hue.js';

export default {
	plugins: [
		tailwindcss(),
		unwrapLayers(),
		// rgb() fallbacks for Chromium < 111, which cannot parse oklch() colours.
		zeroMissingHue(),
		oklabFunction({ preserve: true })
	]
};

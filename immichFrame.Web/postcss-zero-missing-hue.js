/**
 * Tailwind writes its greys as `oklch(L 0 none)`, which the oklab fallback plugin
 * leaves unconverted. A missing hue renders as 0, so spell it out before that runs.
 */
export default function zeroMissingHue() {
	return {
		postcssPlugin: 'zero-missing-oklch-hue',
		Declaration(decl) {
			// Only write on a match: assigning the value makes PostCSS visit the node again.
			const value = decl.value.replace(/(oklch\([^()]*\s)none\)/g, '$10)');
			if (value !== decl.value) decl.value = value;
		}
	};
}

zeroMissingHue.postcss = true;

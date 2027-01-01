/**
 * Chromium < 111 rejects `var(--tw-blur,)` (an empty fallback) when the variable is registered with
 * @property, so Tailwind's filter classes (blur, backdrop-blur, drop-shadow...) do nothing there.
 * Drop the registration of these variables and reset them on every element instead, which keeps
 * them from being inherited just the same.
 */
export default function unregisterOptionalVars() {
	return {
		postcssPlugin: 'unregister-optional-vars',
		OnceExit(root, { Rule, Declaration }) {
			const optional = new Set();
			root.walkDecls((decl) => {
				for (const [, name] of decl.value.matchAll(/var\((--tw-[\w-]+),\s*\)/g)) optional.add(name);
			});

			const unregistered = [];
			root.walkAtRules('property', (atRule) => {
				if (!optional.has(atRule.params)) return;
				unregistered.push(atRule.params);
				atRule.remove();
			});
			if (!unregistered.length) return;

			const reset = new Rule({ selector: '*, ::before, ::after, ::backdrop' });
			for (const prop of unregistered) reset.append(new Declaration({ prop, value: 'initial' }));
			root.prepend(reset);
		}
	};
}

unregisterOptionalVars.postcss = true;

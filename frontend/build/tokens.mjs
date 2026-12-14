export function flattenTokens(tokens) {
  const output = {};
  function add(prefix, values) {
    for (const [key, value] of Object.entries(values ?? {})) {
      const name = key.replace(/[A-Z]/g, letter => '-' + letter.toLowerCase());
      const family = prefix === 'motion-' && key.startsWith('ease') ? '' : prefix;
      const variable = '--' + family + name;
      if (variable in output) throw new Error('Duplicate design token ' + variable);
      output[variable] = String(value);
    }
  }

  for (const group of ['color', 'semantic', 'ui', 'layout']) add('', tokens[group]);
  add('font-', tokens.fonts);
  add('fs-', tokens.fluid?.fs);
  add('space-', tokens.fluid?.space);
  for (const group of ['radius', 'shadow', 'motion', 'z']) add(group + '-', tokens[group]);
  return output;
}

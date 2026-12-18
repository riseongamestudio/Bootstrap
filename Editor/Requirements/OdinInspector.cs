// Odin Inspector comes from the Asset Store, so package.json cannot pull it in.
// Without it every other assembly in this package is left out, and this one line says why.
#if !ODIN_INSPECTOR_4_1
#error RiseOn.Bootstrap needs Odin Inspector. Install it from the Asset Store.
#endif
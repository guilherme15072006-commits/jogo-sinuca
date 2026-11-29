mergeInto(LibraryManager.library, {
  // vibração curta no celular (Android/Chrome; o iPhone ignora)
  SinucaVibrar: function (ms) {
    try { if (navigator.vibrate) navigator.vibrate(ms); } catch (e) {}
  }
});

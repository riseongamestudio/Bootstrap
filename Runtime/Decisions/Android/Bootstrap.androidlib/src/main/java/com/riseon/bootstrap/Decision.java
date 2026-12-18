package com.riseon.bootstrap;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ComponentCallbacks;
import android.content.res.Configuration;

public final class Decision {
    public interface Callback { void picked(int index); void failed(); }
    private static AlertDialog dialog;
    private static Callback owner;
    private static ComponentCallbacks appearance;
    private static Activity host;

    public static boolean isDark(Activity activity) {
        return (activity.getResources().getConfiguration().uiMode & Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES;
    }
    public static void show(Activity activity, String title, String message, String[] choices, Callback callback) {
        if (activity == null) { callback.failed(); return; }
        activity.runOnUiThread(() -> {
            if (dialog != null || choices.length == 0 || choices.length > 3) { callback.failed(); return; }
            try {
                owner = callback;
                host = activity;
                create(activity, title, message, choices, callback);
                appearance = new ComponentCallbacks() {
                    private boolean dark = isDark(activity);
                    @Override public void onConfigurationChanged(Configuration configuration) {
                        boolean next = (configuration.uiMode & Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES;
                        if (owner != callback || dark == next) return;
                        dark = next;
                        try {
                            dialog.dismiss();
                            create(activity, title, message, choices, callback);
                        } catch (RuntimeException error) { clear(); callback.failed(); }
                    }
                    @Override public void onLowMemory() { }
                };
                activity.registerComponentCallbacks(appearance);
            } catch (RuntimeException error) { clear(); callback.failed(); }
        });
    }
    private static void create(Activity activity, String title, String message, String[] choices, Callback callback) {
        int theme = isDark(activity) ? android.R.style.Theme_DeviceDefault_Dialog_Alert : android.R.style.Theme_DeviceDefault_Light_Dialog_Alert;
        AlertDialog.Builder builder = new AlertDialog.Builder(activity, theme).setTitle(title).setMessage(message).setCancelable(false);
        builder.setPositiveButton(choices[0], (view, which) -> finish(callback, 0));
        if (choices.length > 1) builder.setNegativeButton(choices[1], (view, which) -> finish(callback, 1));
        if (choices.length > 2) builder.setNeutralButton(choices[2], (view, which) -> finish(callback, 2));
        dialog = builder.create(); dialog.setCanceledOnTouchOutside(false); dialog.show();
    }
    private static void finish(Callback callback, int index) {
        if (owner != callback) return;
        AlertDialog current = dialog;
        current.setOnDismissListener(view -> {
            if (owner != callback) return;
            clear(); callback.picked(index);
        });
        current.dismiss();
    }
    private static void clear() {
        if (appearance != null && host != null) host.unregisterComponentCallbacks(appearance);
        appearance = null; host = null; dialog = null; owner = null;
    }
    public static void dismiss(Activity activity, Callback callback) {
        if (activity == null) return;
        activity.runOnUiThread(() -> {
            if (owner == callback) { if (dialog != null) dialog.dismiss(); clear(); }
        });
    }
}
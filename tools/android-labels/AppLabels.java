import android.content.Context;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageManager;
import android.os.UserHandle;
import android.util.Base64;
import java.nio.charset.StandardCharsets;

public final class AppLabels {
    public static void main(String[] args) throws Exception {
        Class<?> thread = Class.forName("android.app.ActivityThread");
        Class.forName("android.os.Looper").getMethod("prepareMainLooper").invoke(null);
        java.lang.reflect.Constructor<?> constructor = thread.getDeclaredConstructor();
        constructor.setAccessible(true);
        Object activityThread = constructor.newInstance();
        java.lang.reflect.Field current = thread.getDeclaredField("sCurrentActivityThread");
        current.setAccessible(true);
        current.set(null, activityThread);
        Context context = (Context) thread.getMethod("getSystemContext").invoke(activityThread);
        int userId = Integer.parseInt(args[0]);
        if (userId != 0) {
            UserHandle user = (UserHandle) UserHandle.class.getMethod("of", int.class).invoke(null, userId);
            context = (Context) Context.class.getMethod("createContextAsUser", UserHandle.class, int.class)
                .invoke(context, user, 0);
        }
        PackageManager packages = context.getPackageManager();
        System.out.println("LABELS1");
        for (ApplicationInfo app : packages.getInstalledApplications(0)) {
            try {
                String label = packages.getApplicationLabel(app).toString();
                String encoded = Base64.encodeToString(label.getBytes(StandardCharsets.UTF_8), Base64.NO_WRAP);
                System.out.println(app.packageName + "\t" + encoded);
            } catch (RuntimeException ignored) {
                // The desktop app can still display the package name.
            }
        }
        System.out.flush();
        System.exit(0);
    }
}

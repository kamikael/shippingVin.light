using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace mobile.shippingVin.light
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        /// <summary>Canal des notifications de commande (même identifiant que l'API : FirebasePushSender.AndroidChannelId).</summary>
        public const string OrdersChannelId = "orders";

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            CreateOrdersChannel();
            HandleNotificationTap(Intent);
        }

        /// <summary>App déjà ouverte en arrière-plan : la notification touchée arrive ici.</summary>
        protected override void OnNewIntent(Intent? intent)
        {
            base.OnNewIntent(intent);
            HandleNotificationTap(intent);
        }

        private static void HandleNotificationTap(Intent? intent)
        {
#if FIREBASE
            if (intent is not null)
            {
                Plugin.Firebase.CloudMessaging.FirebaseCloudMessagingImplementation.OnNewIntent(intent);
            }
#endif
        }

        /// <summary>Android 8+ : les notifications passent par un canal (importance haute : son et bandeau).</summary>
        private void CreateOrdersChannel()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(26) || GetSystemService(NotificationService) is not NotificationManager manager)
            {
                return;
            }

            manager.CreateNotificationChannel(new NotificationChannel(OrdersChannelId, "Commandes", NotificationImportance.High)
            {
                Description = "Nouvelles commandes, missions, suivi et paiements",
            });
#if FIREBASE
            Plugin.Firebase.CloudMessaging.FirebaseCloudMessagingImplementation.ChannelId = OrdersChannelId;
#endif
        }
    }
}

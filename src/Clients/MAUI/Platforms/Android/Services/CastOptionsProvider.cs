#if ANDROID
using Android.Content;
using Android.Gms.Cast;
using Android.Gms.Cast.Framework;
using Android.Runtime;

namespace K7.Clients.MAUI.Platforms.Android.Services;

/// <summary>
/// Cast options read by <c>CastContext.GetSharedInstance</c>. The Cast SDK creates this class
/// from its Java name, declared in AndroidManifest.xml
/// (<c>com.google.android.gms.cast.framework.OPTIONS_PROVIDER_CLASS_NAME</c>); without it,
/// CastContext throws and Cast is never available.
/// </summary>
[Register("com.k7.maui.CastOptionsProvider")]
public sealed class CastOptionsProvider : Java.Lang.Object, IOptionsProvider
{
    public CastOptions GetCastOptions(Context appContext)
    {
        return new CastOptions.Builder()
            .SetReceiverApplicationId(CastMediaControlIntent.DefaultMediaReceiverApplicationId)
            .Build();
    }

    public IList<SessionProvider>? GetAdditionalSessionProviders(Context appContext)
    {
        return null;
    }
}
#endif

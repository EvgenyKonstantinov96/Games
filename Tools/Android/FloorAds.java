package com.zombiesurvival.ads;

import android.app.Activity;
import android.os.Handler;
import android.os.Looper;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.FrameLayout;
import com.yandex.mobile.ads.banner.*;
import com.yandex.mobile.ads.common.*;
import com.yandex.mobile.ads.interstitial.*;
import com.yandex.mobile.ads.rewarded.*;
import java.util.concurrent.ConcurrentLinkedQueue;

// All SDK work runs on Android's main looper. Unity drains the queue on its own thread.
public final class FloorAds {
    private final Activity host;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final ConcurrentLinkedQueue<String> events = new ConcurrentLinkedQueue<>();
    private final String[] units;
    private final Slot[] slots = new Slot[4];
    private BannerAdView banner;
    private boolean closed, initialized;
    private int showing = -1;
    private int width, top, maxHeight;

    public FloorAds(Activity activity, String ids) {
        host = activity;
        units = ids.split(",");
        ui.post(() -> {
            if (closed) return;
            try { initialize(); }
            catch (RuntimeException error) { android.util.Log.w("ZSR","Ad initialization unavailable",error); }
        });
    }

    private void initialize() {
        MobileAds.setUserConsent(false);
        MobileAds.setLocationConsent(false);
        MobileAds.setAppAdAnalyticsReporting(false);
        MobileAds.initialize(host, () -> ui.post(() -> {
            if (closed || initialized) return;
            initialized = true;
            for (int i=0; i<slots.length; ++i) {
                slots[i] = new Slot(i);
                slots[i].load();
            }
            attach();
        }));
    }

    public String poll() { return events.poll(); }

    private final class Slot {
        final int index;
        RewardedAdLoader rewardLoader;
        InterstitialAdLoader breakLoader;
        RewardedAd reward;
        InterstitialAd inter;
        int generation, failures;
        Slot(int index) { this.index = index; }

        void load() {
            if (closed || host.isFinishing()) return;
            final int version = ++generation;
            try {
                ui.postDelayed(() -> failed(version), 60000);
                AdRequestConfiguration request = new AdRequestConfiguration.Builder(units[index]).build();
                if (index == 3) {
                    breakLoader = new InterstitialAdLoader(host);
                    breakLoader.setAdLoadListener(new InterstitialAdLoadListener() {
                        public void onAdLoaded(InterstitialAd ad) {
                            if (generation != version || closed) return;
                            inter = ad;
                            loaded();
                        }
                        public void onAdFailedToLoad(AdRequestError error) { failed(version); }
                    });
                    breakLoader.loadAd(request);
                } else {
                    rewardLoader = new RewardedAdLoader(host);
                    rewardLoader.setAdLoadListener(new RewardedAdLoadListener() {
                        public void onAdLoaded(RewardedAd ad) {
                            if (generation != version || closed) return;
                            reward = ad;
                            loaded();
                        }
                        public void onAdFailedToLoad(AdRequestError error) { failed(version); }
                    });
                    rewardLoader.loadAd(request);
                }
            } catch (RuntimeException error) { failed(version); }
        }
        void loaded() {
            ++generation;
            releaseLoaders();
            failures = 0;
            events.add("ready"+index);
            int version = generation;
            ui.postDelayed(() -> {
                if (closed || version != generation || showing == index) return;
                events.add("empty"+index);
                clear();
                load();
            }, 45 * 60_000L);
        }
        void failed(int version) {
            if (closed || generation != version) return;
            ++generation;
            releaseLoaders();
            ui.postDelayed(this::load, 15000L << Math.min(failures++,4));
        }
        void releaseLoaders() {
            if (rewardLoader != null) rewardLoader.setAdLoadListener(null);
            if (breakLoader != null) breakLoader.setAdLoadListener(null);
            rewardLoader = null;
            breakLoader = null;
        }
        void clear() {
            ++generation;
            releaseLoaders();
            if (reward != null) reward.setAdEventListener(null);
            if (inter != null) inter.setAdEventListener(null);
            reward = null;
            inter = null;
        }
        void present(String token) {
            showing = index;
            final class Listener implements RewardedAdEventListener, InterstitialAdEventListener {
                boolean earned, finished;
                public void onAdClicked() {}
                public void onAdShown() {}
                public void onAdImpression(ImpressionData data) {}
                public void onRewarded(Reward value) { earned = true; }
                public void onAdFailedToShow(AdError error) { finish(false); }
                public void onAdDismissed() { finish(earned); }
                void finish(boolean grant) {
                    if (closed || finished) return;
                    finished = true;
                    showing = -1;
                    events.add((grant ? "grant" : "close")+token);
                    clear();
                    load();
                }
            }
            Listener listener = new Listener();
            try {
                if (host.isFinishing() || !host.hasWindowFocus()) listener.finish(false);
                else if (reward != null) { reward.setAdEventListener(listener); reward.show(host); }
                else if (inter != null) { inter.setAdEventListener(listener); inter.show(host); }
                else listener.finish(false);
            } catch (RuntimeException error) { listener.finish(false); }
        }
    }

    public void show(int slot, String token) {
        ui.post(() -> {
            if (closed || !initialized || showing >= 0) events.add("close"+token);
            else slots[slot].present(token);
        });
    }

    public void reserve(int pixels, int inset, int height) {
        ui.post(() -> {
            detach();
            width = pixels;
            top = inset;
            maxHeight = height;
            attach();
        });
    }

    private void attach() {
        if (closed || !initialized || width <= 0 || banner != null || host.isFinishing()) return;
        try {
            int dp = (int)(width / host.getResources().getDisplayMetrics().density);
            if (dp < 300) return;
            BannerAdSize size = BannerAdSize.stickySize(host, dp);
            int height = size.getHeightInPixels(host);
            if (height <= 0 || height > maxHeight) return;
            BannerAdView view = new BannerAdView(host);
            banner = view;
            view.setAdUnitId(units[4]);
            view.setAdSize(size);
            view.setVisibility(View.INVISIBLE);
            view.setBannerAdEventListener(new BannerAdEventListener() {
                public void onAdLoaded() { if (banner == view) view.setVisibility(View.VISIBLE); }
                public void onAdFailedToLoad(AdRequestError error) {
                    if (banner != view) return;
                    detach();
                    ui.postDelayed(FloorAds.this::attach,60000);
                }
                public void onAdClicked() {}
                public void onLeftApplication() {}
                public void onReturnedToApplication() {}
                public void onImpression(ImpressionData data) {}
            });
            FrameLayout.LayoutParams params = new FrameLayout.LayoutParams(width,height,Gravity.TOP|Gravity.CENTER_HORIZONTAL);
            params.topMargin = top;
            host.addContentView(view,params);
            view.loadAd(new AdRequest.Builder().build());
        } catch (RuntimeException error) { detach(); }
    }
    private void detach() {
        BannerAdView old = banner;
        banner = null;
        if (old == null) return;
        old.setBannerAdEventListener(null);
        if (old.getParent() instanceof ViewGroup) ((ViewGroup)old.getParent()).removeView(old);
        old.destroy();
    }
    public void dispose() {
        ui.post(() -> {
            closed = true;
            ui.removeCallbacksAndMessages(null);
            detach();
            for (Slot slot : slots) if (slot != null) slot.clear();
        });
    }
}

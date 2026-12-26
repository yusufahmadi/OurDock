using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using OurDock.Models;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace OurDock.Services;

public static class WallpaperTransitionAnimator
{
    private static EventHandler? _activeFrameHandler;

    public static WallpaperTransitionEffect ResolveEffect(WallpaperTransitionEffect effect)
    {
        if (effect != WallpaperTransitionEffect.Random)
            return effect;

        var choices = Enum.GetValues<WallpaperTransitionEffect>()
            .Where(e => e != WallpaperTransitionEffect.Random)
            .ToArray();
        return choices[Random.Shared.Next(choices.Length)];
    }

    public static void Reset(
        FrameworkElement newLayer,
        ScaleTransform newScale,
        SkewTransform newSkew,
        TranslateTransform newTranslate,
        Canvas effectCanvas)
    {
        if (_activeFrameHandler is not null)
        {
            CompositionTarget.Rendering -= _activeFrameHandler;
            _activeFrameHandler = null;
        }

        newLayer.BeginAnimation(UIElement.OpacityProperty, null);
        newScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        newScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        newSkew.BeginAnimation(SkewTransform.AngleXProperty, null);
        newTranslate.BeginAnimation(TranslateTransform.XProperty, null);

        newLayer.Opacity = 1;
        newScale.ScaleX = 1;
        newScale.ScaleY = 1;
        newSkew.AngleX = 0;
        newSkew.AngleY = 0;
        newTranslate.X = 0;
        newTranslate.Y = 0;
        newLayer.Clip = null;
        newLayer.OpacityMask = null;
        effectCanvas.Children.Clear();
    }

    /// <summary>
    /// Runs the selected transition animation on a reusable layer/canvas pair and returns total duration (ms).
    /// </summary>
    public static int Run(
        FrameworkElement newLayer,
        ScaleTransform newScale,
        SkewTransform newSkew,
        TranslateTransform newTranslate,
        Canvas effectCanvas,
        double w,
        double h,
        WallpaperTransitionEffect requestedEffect,
        FrameworkElement? oldLayer = null)
    {
        Reset(newLayer, newScale, newSkew, newTranslate, effectCanvas);
        var effect = ResolveEffect(requestedEffect);

        var easeOut = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var easeInOut = new SineEase { EasingMode = EasingMode.EaseInOut };
        int totalMs = 560;

        switch (effect)
        {
            case WallpaperTransitionEffect.Fade:
                newLayer.Opacity = 0;
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(560)) { EasingFunction = easeInOut });
                break;

            case WallpaperTransitionEffect.Slide:
                newLayer.Opacity = 0.25;
                newTranslate.X = w;
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = easeOut });
                newTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(w, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = easeOut });
                break;

            case WallpaperTransitionEffect.Whip:
                newLayer.Opacity = 0.35;
                newTranslate.X = w * 1.05;
                newSkew.AngleX = -20;
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = easeOut });
                newTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(w * 1.05, 0, TimeSpan.FromMilliseconds(460)) { EasingFunction = easeOut });
                newSkew.BeginAnimation(SkewTransform.AngleXProperty, new DoubleAnimation(-20, 0, TimeSpan.FromMilliseconds(480)) { EasingFunction = easeOut });
                for (int i = 0; i < 6; i++)
                {
                    var streak = new Rectangle
                    {
                        Width = w * (0.35 + Random.Shared.NextDouble() * 0.45),
                        Height = Math.Max(2, h * 0.008),
                        Fill = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF))
                    };
                    Canvas.SetLeft(streak, w * 0.4);
                    Canvas.SetTop(streak, Random.Shared.NextDouble() * h);
                    effectCanvas.Children.Add(streak);
                    var strTr = new TranslateTransform();
                    streak.RenderTransform = strTr;
                    strTr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(w * 0.5, -w * 0.8, TimeSpan.FromMilliseconds(340)) { EasingFunction = easeOut });
                    streak.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.85, 0, TimeSpan.FromMilliseconds(340)));
                }
                break;

            case WallpaperTransitionEffect.Zoom:
                newLayer.Opacity = 0;
                newScale.ScaleX = 1.20;
                newScale.ScaleY = 1.20;
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = easeOut });
                newScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.20, 1.0, TimeSpan.FromMilliseconds(540)) { EasingFunction = easeOut });
                newScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.20, 1.0, TimeSpan.FromMilliseconds(540)) { EasingFunction = easeOut });
                break;

            case WallpaperTransitionEffect.Breathe:
                newLayer.Opacity = 0;
                newScale.ScaleX = 0.94;
                newScale.ScaleY = 0.94;
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(620)) { EasingFunction = easeInOut });
                newScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(680)) { EasingFunction = easeInOut });
                newScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(680)) { EasingFunction = easeInOut });
                totalMs = 700;
                break;

            case WallpaperTransitionEffect.Wrap:
            {
                newScale.ScaleX = 0.08;
                newTranslate.X = -w * 0.35;
                newLayer.Opacity = 0.35;
                var wrapStop1 = new GradientStop(Colors.White, 0.0);
                var wrapStop2 = new GradientStop(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), 0.15);
                var wrapMask = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0.5), EndPoint = new System.Windows.Point(1, 0.5) };
                wrapMask.GradientStops.Add(wrapStop1);
                wrapMask.GradientStops.Add(wrapStop2);
                newLayer.OpacityMask = wrapMask;
                wrapStop2.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), Colors.White, TimeSpan.FromMilliseconds(460)) { EasingFunction = easeOut });
                newScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.08, 1.0, TimeSpan.FromMilliseconds(560)) { EasingFunction = easeOut });
                newTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-w * 0.35, 0, TimeSpan.FromMilliseconds(560)) { EasingFunction = easeOut });
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(400)) { EasingFunction = easeOut });
                totalMs = 580;
                break;
            }

            case WallpaperTransitionEffect.Circle:
            {
                var stopInner = new GradientStop(Colors.White, 0.0);
                var stopEdge = new GradientStop(Colors.Transparent, 0.02);
                var mask = new RadialGradientBrush
                {
                    Center = new System.Windows.Point(0.5, 0.5),
                    GradientOrigin = new System.Windows.Point(0.5, 0.5),
                    RadiusX = 0.01,
                    RadiusY = 0.01
                };
                mask.GradientStops.Add(stopInner);
                mask.GradientStops.Add(stopEdge);
                newLayer.OpacityMask = mask;

                var dur = TimeSpan.FromMilliseconds(560);
                mask.BeginAnimation(RadialGradientBrush.RadiusXProperty, new DoubleAnimation(0.01, 1.35, dur) { EasingFunction = easeInOut });
                mask.BeginAnimation(RadialGradientBrush.RadiusYProperty, new DoubleAnimation(0.01, 1.35, dur) { EasingFunction = easeInOut });
                stopInner.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(0.0, 0.88, dur) { EasingFunction = easeInOut });
                stopEdge.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(0.02, 1.0, dur) { EasingFunction = easeInOut });
                totalMs = 580;
                break;
            }

            case WallpaperTransitionEffect.Ink:
                RunInkAnimation(newLayer, w, h);
                totalMs = 3000;
                break;

            case WallpaperTransitionEffect.Flow:
                RunFlowAnimation(newLayer, w, h);
                totalMs = 950;
                break;

            case WallpaperTransitionEffect.Glitch:
                RunGlitchAnimation(newLayer, newTranslate, effectCanvas, w, h);
                break;

            case WallpaperTransitionEffect.Burn:
                RunBurnAnimation(newLayer, effectCanvas, w, h);
                totalMs = 1250;
                break;

            case WallpaperTransitionEffect.Freeze:
                RunFreezeAnimation(newLayer, effectCanvas, w, h);
                totalMs = 800;
                break;

            case WallpaperTransitionEffect.Dust:
                RunDustAnimation(newLayer, effectCanvas, w, h);
                totalMs = 1000;
                break;

            case WallpaperTransitionEffect.Anime:
                RunAnimeAnimation(newLayer, newScale, newSkew, effectCanvas, w, h);
                break;

            case WallpaperTransitionEffect.Slash:
                RunSlashAnimation(newLayer, oldLayer, effectCanvas, w, h);
                totalMs = 640;
                break;
        }

        return totalMs;
    }

    private static void RunInkAnimation(FrameworkElement newLayer, double w, double h)
    {
        const int maskW = 400;
        const int maskH = 225;
        int totalPixels = maskW * maskH;
        float[] thresholds = new float[totalPixels];

        // 7 organic ink-drop origins with staggered start bias
        var seeds = new (float X, float Y, float Bias)[]
        {
            (0.22f, 0.25f, 0.00f),
            (0.80f, 0.72f, 0.08f),
            (0.50f, 0.48f, 0.14f),
            (0.16f, 0.76f, 0.18f),
            (0.76f, 0.20f, 0.22f),
            (0.46f, 0.88f, 0.26f),
            (0.44f, 0.12f, 0.28f)
        };

        int seedOffset = Random.Shared.Next(10000);
        float aspect = (float)(w / Math.Max(1.0, h));
        float minVal = float.MaxValue;
        float maxVal = float.MinValue;

        for (int y = 0; y < maskH; y++)
        {
            float ny = y / (float)(maskH - 1);
            int row = y * maskW;
            for (int x = 0; x < maskW; x++)
            {
                float nx = x / (float)(maskW - 1);

                float minDist = float.MaxValue;
                for (int s = 0; s < seeds.Length; s++)
                {
                    float dx = (nx - seeds[s].X) * aspect;
                    float dy = ny - seeds[s].Y;
                    float d = MathF.Sqrt(dx * dx + dy * dy) + seeds[s].Bias;
                    if (d < minDist) minDist = d;
                }

                // Multi-octave organic ink bleed noise + fine splatter droplets
                float n1 = FbmNoise(nx * 6.5f * aspect, ny * 6.5f, seedOffset);
                float n2 = ValueNoise(nx * 24.0f * aspect, ny * 24.0f, seedOffset + 97);
                float v = minDist * 0.72f + (n1 - 0.5f) * 0.48f + (n2 - 0.5f) * 0.18f;

                thresholds[row + x] = v;
                if (v < minVal) minVal = v;
                if (v > maxVal) maxVal = v;
            }
        }

        NormalizeThresholds(thresholds, minVal, maxVal, 0.02f, 0.94f);
        StartNoiseMaskLoop(newLayer, maskW, maskH, thresholds, durationMs: 2900.0, edgeSoftness: 0.032f);
    }

    private static void RunFlowAnimation(FrameworkElement newLayer, double w, double h)
    {
        const int maskW = 360;
        const int maskH = 202;
        int totalPixels = maskW * maskH;
        float[] thresholds = new float[totalPixels];
        int seed = Random.Shared.Next(10000);
        float aspect = (float)(w / Math.Max(1.0, h));
        float minVal = float.MaxValue;
        float maxVal = float.MinValue;

        for (int y = 0; y < maskH; y++)
        {
            float ny = y / (float)(maskH - 1);
            int row = y * maskW;
            for (int x = 0; x < maskW; x++)
            {
                float nx = x / (float)(maskW - 1);
                float wave = FbmNoise(nx * 4.5f * aspect, ny * 4.5f, seed);
                float v = (nx * 0.72f + ny * 0.28f) + (wave - 0.5f) * 0.28f;
                thresholds[row + x] = v;
                if (v < minVal) minVal = v;
                if (v > maxVal) maxVal = v;
            }
        }

        NormalizeThresholds(thresholds, minVal, maxVal, 0.02f, 0.84f);
        StartNoiseMaskLoop(newLayer, maskW, maskH, thresholds, durationMs: 880.0, edgeSoftness: 0.14f);
    }

    private static void NormalizeThresholds(float[] thresholds, float minVal, float maxVal, float targetMin, float targetSpan)
    {
        float invRange = 1.0f / Math.Max(0.001f, maxVal - minVal);
        for (int i = 0; i < thresholds.Length; i++)
            thresholds[i] = targetMin + ((thresholds[i] - minVal) * invRange) * targetSpan;
    }

    private static void StartNoiseMaskLoop(
        FrameworkElement newLayer,
        int maskW,
        int maskH,
        float[] thresholds,
        double durationMs,
        float edgeSoftness,
        int startDelayMs = 0,
        Action<float>? onFrame = null)
    {
        int totalPixels = maskW * maskH;
        var maskBmp = new WriteableBitmap(maskW, maskH, 96, 96, PixelFormats.Bgra32, null);
        byte[] pixels = new byte[totalPixels * 4];
        var maskBrush = new ImageBrush(maskBmp) { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(maskBrush, BitmapScalingMode.Linear);
        newLayer.OpacityMask = maskBrush;

        var startUtc = DateTime.UtcNow.AddMilliseconds(startDelayMs);

        void OnRender(object? sender, EventArgs e)
        {
            double elapsed = (DateTime.UtcNow - startUtc).TotalMilliseconds;
            if (elapsed < 0) return;

            float progress = (float)Math.Clamp(elapsed / durationMs, 0.0, 1.0);
            for (int i = 0; i < totalPixels; i++)
            {
                float diff = (progress - thresholds[i]) / edgeSoftness;
                byte a = diff <= 0f ? (byte)0 : (diff >= 1f ? (byte)255 : (byte)(diff * 255f));
                pixels[i * 4 + 3] = a;
            }

            maskBmp.WritePixels(new Int32Rect(0, 0, maskW, maskH), pixels, maskW * 4, 0);
            onFrame?.Invoke(progress);

            if (progress >= 1.0f)
            {
                CompositionTarget.Rendering -= OnRender;
                if (_activeFrameHandler == OnRender)
                    _activeFrameHandler = null;
                newLayer.OpacityMask = null;
            }
        }

        _activeFrameHandler = OnRender;
        CompositionTarget.Rendering += OnRender;
    }

    private static float FbmNoise(float x, float y, int seed)
    {
        float sum = 0f;
        float amp = 0.55f;
        float freq = 1.0f;
        for (int o = 0; o < 3; o++)
        {
            sum += ValueNoise(x * freq, y * freq, seed + o * 31) * amp;
            freq *= 2.05f;
            amp *= 0.48f;
        }
        return sum;
    }

    private static float ValueNoise(float x, float y, int seed)
    {
        int x0 = (int)MathF.Floor(x);
        int y0 = (int)MathF.Floor(y);
        float tx = x - x0;
        float ty = y - y0;
        tx = tx * tx * (3f - 2f * tx);
        ty = ty * ty * (3f - 2f * ty);

        float v00 = Hash2D(x0, y0, seed);
        float v10 = Hash2D(x0 + 1, y0, seed);
        float v01 = Hash2D(x0, y0 + 1, seed);
        float v11 = Hash2D(x0 + 1, y0 + 1, seed);

        float ix0 = v00 + (v10 - v00) * tx;
        float ix1 = v01 + (v11 - v01) * tx;
        return ix0 + (ix1 - ix0) * ty;
    }

    private static float Hash2D(int x, int y, int seed)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 1442695041;
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7FFFFFFF) / (float)int.MaxValue;
        }
    }

    private static void RunGlitchAnimation(FrameworkElement newLayer, TranslateTransform newTranslate, Canvas effectCanvas, double w, double h)
    {
        newLayer.Opacity = 0;
        var opAnim = new DoubleAnimationUsingKeyFrames();
        opAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(60))));
        opAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.8, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
        opAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.45, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210))));
        opAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(290))));
        newLayer.BeginAnimation(UIElement.OpacityProperty, opAnim);

        double shift = Math.Max(10, w * 0.02);
        var xAnim = new DoubleAnimationUsingKeyFrames();
        xAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(-shift, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(50))));
        xAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(shift * 0.85, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
        xAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(-shift * 0.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(190))));
        xAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(shift * 0.3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
        xAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));
        newTranslate.BeginAnimation(TranslateTransform.XProperty, xAnim);

        for (int i = 0; i < 14; i++)
        {
            var barColor = (i % 3) switch
            {
                0 => Color.FromArgb(0xA8, 0x00, 0xF0, 0xFF),
                1 => Color.FromArgb(0xA8, 0xFF, 0x2A, 0x6D),
                _ => Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)
            };
            var bar = new Rectangle
            {
                Width = w * (0.25 + Random.Shared.NextDouble() * 0.65),
                Height = Math.Max(2.5, (h * 0.012) + Random.Shared.NextDouble() * (h * 0.025)),
                Fill = new SolidColorBrush(barColor)
            };
            Canvas.SetLeft(bar, Random.Shared.NextDouble() * w * 0.35);
            Canvas.SetTop(bar, Random.Shared.NextDouble() * h);
            effectCanvas.Children.Add(bar);
            var tr = new TranslateTransform();
            bar.RenderTransform = tr;
            double jx = (Random.Shared.NextDouble() - 0.5) * (w * 0.16);
            tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, jx, TimeSpan.FromMilliseconds(340 + i * 14)));
            bar.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.95, 0, TimeSpan.FromMilliseconds(340 + i * 14)));
        }
    }

    private static void RunBurnAnimation(FrameworkElement newLayer, Canvas effectCanvas, double w, double h)
    {
        const int maskW = 360;
        const int maskH = 202;
        int totalPixels = maskW * maskH;
        float[] thresholds = new float[totalPixels];
        int seed = Random.Shared.Next(10000);
        float aspect = (float)(w / Math.Max(1.0, h));
        float minVal = float.MaxValue;
        float maxVal = float.MinValue;

        var burnCenters = new (float X, float Y, float Bias)[]
        {
            (0.48f, 0.52f, 0.00f),
            (0.32f, 0.40f, 0.08f),
            (0.66f, 0.46f, 0.12f)
        };

        for (int y = 0; y < maskH; y++)
        {
            float ny = y / (float)(maskH - 1);
            int row = y * maskW;
            for (int x = 0; x < maskW; x++)
            {
                float nx = x / (float)(maskW - 1);
                float minDist = float.MaxValue;
                for (int s = 0; s < burnCenters.Length; s++)
                {
                    float dx = (nx - burnCenters[s].X) * aspect;
                    float dy = ny - burnCenters[s].Y;
                    float d = MathF.Sqrt(dx * dx + dy * dy) + burnCenters[s].Bias;
                    if (d < minDist) minDist = d;
                }

                float flameNoise = FbmNoise(nx * 7.5f * aspect, ny * 7.5f, seed);
                float v = minDist * 0.78f + (flameNoise - 0.5f) * 0.36f;
                thresholds[row + x] = v;
                if (v < minVal) minVal = v;
                if (v > maxVal) maxVal = v;
            }
        }

        NormalizeThresholds(thresholds, minVal, maxVal, 0.03f, 0.88f);

        // Glowing ember + charred paper rim rendered directly along the organic burn front
        var edgeBmp = new WriteableBitmap(maskW, maskH, 96, 96, PixelFormats.Bgra32, null);
        byte[] edgePixels = new byte[totalPixels * 4];
        var edgeImg = new System.Windows.Controls.Image
        {
            Width = w,
            Height = h,
            Stretch = Stretch.Fill,
            Source = edgeBmp,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(edgeImg, BitmapScalingMode.Linear);
        effectCanvas.Children.Add(edgeImg);

        StartNoiseMaskLoop(
            newLayer,
            maskW,
            maskH,
            thresholds,
            durationMs: 1150.0,
            edgeSoftness: 0.028f,
            onFrame: progress =>
            {
                for (int i = 0; i < totalPixels; i++)
                {
                    float d = progress - thresholds[i];
                    int idx = i * 4;
                    if (d >= -0.02f && d < 0.015f)
                    {
                        // Hot glowing ember core (bright yellow-orange)
                        float k = 1f - MathF.Abs(d) / 0.022f;
                        byte a = (byte)(Math.Clamp(k, 0f, 1f) * 245f);
                        edgePixels[idx] = 0x20;
                        edgePixels[idx + 1] = (byte)(0x65 + k * 0x85);
                        edgePixels[idx + 2] = 0xFF;
                        edgePixels[idx + 3] = a;
                    }
                    else if (d >= 0.015f && d < 0.048f)
                    {
                        // Charred soot rim fading out
                        float k = 1f - (d - 0.015f) / 0.033f;
                        edgePixels[idx] = 0x10;
                        edgePixels[idx + 1] = 0x14;
                        edgePixels[idx + 2] = 0x22;
                        edgePixels[idx + 3] = (byte)(Math.Clamp(k, 0f, 1f) * 195f);
                    }
                    else
                    {
                        edgePixels[idx + 3] = 0;
                    }
                }
                edgeBmp.WritePixels(new Int32Rect(0, 0, maskW, maskH), edgePixels, maskW * 4, 0);
                if (progress >= 1.0f)
                    edgeImg.Opacity = 0;
            });

        var easeBurn = new CubicEase { EasingMode = EasingMode.EaseInOut };

        // Flying charred ash flakes & glowing embers
        for (int i = 0; i < 28; i++)
        {
            bool isEmber = i % 3 == 0;
            double sz = Math.Max(3.5, (w * 0.008) + Random.Shared.NextDouble() * (w * 0.016));
            var flake = new Polygon
            {
                Points =
                [
                    new System.Windows.Point(0, 0),
                    new System.Windows.Point(sz, sz * 0.3),
                    new System.Windows.Point(sz * 0.75, sz),
                    new System.Windows.Point(sz * 0.15, sz * 0.7)
                ],
                Fill = new SolidColorBrush(isEmber
                    ? Color.FromArgb(0xEE, 0xFF, (byte)(0x55 + Random.Shared.Next(90)), 0x10)
                    : Color.FromArgb(0xE0, 0x26, 0x1D, 0x1A)),
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5)
            };

            double sx = w * (0.25 + Random.Shared.NextDouble() * 0.50);
            double sy = h * (0.25 + Random.Shared.NextDouble() * 0.55);
            Canvas.SetLeft(flake, sx);
            Canvas.SetTop(flake, sy);

            var tg = new TransformGroup();
            var tr = new TranslateTransform();
            var rot = new RotateTransform(Random.Shared.Next(360));
            tg.Children.Add(rot);
            tg.Children.Add(tr);
            flake.RenderTransform = tg;
            effectCanvas.Children.Add(flake);

            int delayMs = Random.Shared.Next(180);
            double dx = (Random.Shared.NextDouble() - 0.2) * (w * 0.28);
            double dy = -(h * 0.18) - Random.Shared.NextDouble() * (h * 0.35);
            tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, dx, TimeSpan.FromMilliseconds(540)) { BeginTime = TimeSpan.FromMilliseconds(delayMs), EasingFunction = easeBurn });
            tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, dy, TimeSpan.FromMilliseconds(540)) { BeginTime = TimeSpan.FromMilliseconds(delayMs), EasingFunction = easeBurn });
            rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(rot.Angle, rot.Angle + 140 + Random.Shared.Next(180), TimeSpan.FromMilliseconds(540)) { BeginTime = TimeSpan.FromMilliseconds(delayMs) });

            var op = new DoubleAnimationUsingKeyFrames();
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delayMs))));
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delayMs + 90))));
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delayMs + 520))));
            flake.BeginAnimation(UIElement.OpacityProperty, op);
        }
    }

    private static void RunFreezeAnimation(FrameworkElement newLayer, Canvas effectCanvas, double w, double h)
    {
        // Phase 1 (0-230ms): Crystallize over old wallpaper, then smoothly shatter & reveal new wallpaper
        const int maskW = 320;
        const int maskH = 180;
        int totalPixels = maskW * maskH;
        float[] thresholds = new float[totalPixels];
        int seed = Random.Shared.Next(10000);
        float aspect = (float)(w / Math.Max(1.0, h));
        float minVal = float.MaxValue;
        float maxVal = float.MinValue;

        for (int y = 0; y < maskH; y++)
        {
            float ny = y / (float)(maskH - 1);
            int row = y * maskW;
            for (int x = 0; x < maskW; x++)
            {
                float nx = x / (float)(maskW - 1);
                float dx = (nx - 0.5f) * aspect;
                float dy = ny - 0.5f;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                float facet = MathF.Abs(FbmNoise(nx * 10f * aspect, ny * 10f, seed) - 0.5f);
                float v = dist * 0.7f + facet * 0.55f;
                thresholds[row + x] = v;
                if (v < minVal) minVal = v;
                if (v > maxVal) maxVal = v;
            }
        }

        NormalizeThresholds(thresholds, minVal, maxVal, 0.02f, 0.88f);
        StartNoiseMaskLoop(newLayer, maskW, maskH, thresholds, durationMs: 480.0, edgeSoftness: 0.08f, startDelayMs: 220);

        // Frost sheet during crystallize phase
        var frostSheet = new Rectangle
        {
            Width = w,
            Height = h,
            Fill = new RadialGradientBrush(
                Color.FromArgb(0x66, 0xE8, 0xFA, 0xFF),
                Color.FromArgb(0xC8, 0x7A, 0xD8, 0xFF))
        };
        effectCanvas.Children.Add(frostSheet);
        var frostOp = new DoubleAnimationUsingKeyFrames();
        frostOp.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        frostOp.KeyFrames.Add(new LinearDoubleKeyFrame(0.92, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
        frostOp.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(250))));
        frostSheet.BeginAnimation(UIElement.OpacityProperty, frostOp);

        // Ice crystal crack lines radiating from center
        double cx = w / 2.0;
        double cy = h / 2.0;
        for (int i = 0; i < 9; i++)
        {
            double angle = (i / 9.0) * Math.PI * 2.0 + (Random.Shared.NextDouble() - 0.5) * 0.25;
            double r1 = Math.Min(w, h) * 0.18;
            double r2 = Math.Max(w, h) * 0.65;
            var crack = new Polyline
            {
                Stroke = new SolidColorBrush(Color.FromArgb(0xEE, 0xE8, 0xFB, 0xFF)),
                StrokeThickness = Math.Max(1.6, w * 0.003),
                Points =
                [
                    new System.Windows.Point(cx, cy),
                    new System.Windows.Point(cx + Math.Cos(angle + 0.08) * r1, cy + Math.Sin(angle + 0.08) * r1),
                    new System.Windows.Point(cx + Math.Cos(angle) * r2, cy + Math.Sin(angle) * r2)
                ]
            };
            effectCanvas.Children.Add(crack);
            var crackOp = new DoubleAnimationUsingKeyFrames();
            crackOp.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(40))));
            crackOp.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
            crackOp.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));
            crack.BeginAnimation(UIElement.OpacityProperty, crackOp);
        }

        // Phase 2 (230-680ms): Shatter into flying ice crystal shards
        var shatterEase = new CubicEase { EasingMode = EasingMode.EaseOut };
        for (int i = 0; i < 16; i++)
        {
            double angle = (i / 16.0) * Math.PI * 2.0 + (Random.Shared.NextDouble() - 0.5) * 0.2;
            double sw = Math.Max(22, w * (0.09 + Random.Shared.NextDouble() * 0.08));
            double sh = Math.Max(18, h * (0.10 + Random.Shared.NextDouble() * 0.09));
            var shard = new Polygon
            {
                Points =
                [
                    new System.Windows.Point(0, sh * 0.2),
                    new System.Windows.Point(sw * 0.85, 0),
                    new System.Windows.Point(sw, sh * 0.9),
                    new System.Windows.Point(sw * 0.25, sh)
                ],
                Fill = new SolidColorBrush(Color.FromArgb(0x98, 0xB8, 0xEE, 0xFF)),
                Stroke = new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = 1.4,
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                Opacity = 0
            };

            double sx = cx + Math.Cos(angle) * (w * 0.14) - sw / 2.0;
            double sy = cy + Math.Sin(angle) * (h * 0.14) - sh / 2.0;
            Canvas.SetLeft(shard, sx);
            Canvas.SetTop(shard, sy);

            var tg = new TransformGroup();
            var tr = new TranslateTransform();
            var rot = new RotateTransform(Random.Shared.Next(60) - 30);
            var sc = new ScaleTransform(1, 1);
            tg.Children.Add(sc);
            tg.Children.Add(rot);
            tg.Children.Add(tr);
            shard.RenderTransform = tg;
            effectCanvas.Children.Add(shard);

            double burstDist = Math.Max(w, h) * (0.28 + Random.Shared.NextDouble() * 0.22);
            double dx = Math.Cos(angle) * burstDist;
            double dy = Math.Sin(angle) * burstDist + (h * 0.16);

            var start = TimeSpan.FromMilliseconds(230);
            var dur = TimeSpan.FromMilliseconds(430);
            tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, dx, dur) { BeginTime = start, EasingFunction = shatterEase });
            tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, dy, dur) { BeginTime = start, EasingFunction = shatterEase });
            rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(rot.Angle, rot.Angle + (Random.Shared.NextDouble() - 0.5) * 160, dur) { BeginTime = start });
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.45, dur) { BeginTime = start });
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.45, dur) { BeginTime = start });

            var shardOp = new DoubleAnimationUsingKeyFrames();
            shardOp.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            shardOp.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(start)));
            shardOp.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(660))));
            shard.BeginAnimation(UIElement.OpacityProperty, shardOp);
        }
    }

    private static void RunDustAnimation(FrameworkElement newLayer, Canvas effectCanvas, double w, double h)
    {
        const int maskW = 360;
        const int maskH = 202;
        int totalPixels = maskW * maskH;
        float[] thresholds = new float[totalPixels];
        int seed = Random.Shared.Next(10000);
        float aspect = (float)(w / Math.Max(1.0, h));
        float minVal = float.MaxValue;
        float maxVal = float.MinValue;

        for (int y = 0; y < maskH; y++)
        {
            float ny = y / (float)(maskH - 1);
            int row = y * maskW;
            for (int x = 0; x < maskW; x++)
            {
                float nx = x / (float)(maskW - 1);
                float grain = ValueNoise(nx * 44f * aspect, ny * 44f, seed);
                float wind = FbmNoise(nx * 6f * aspect, ny * 6f, seed + 53);
                float v = nx * 0.42f + grain * 0.42f + (wind - 0.5f) * 0.25f;
                thresholds[row + x] = v;
                if (v < minVal) minVal = v;
                if (v > maxVal) maxVal = v;
            }
        }

        NormalizeThresholds(thresholds, minVal, maxVal, 0.02f, 0.90f);
        StartNoiseMaskLoop(newLayer, maskW, maskH, thresholds, durationMs: 900.0, edgeSoftness: 0.055f);

        for (int i = 0; i < 32; i++)
        {
            double size = Math.Max(2.5, (w * 0.006) + Random.Shared.NextDouble() * (w * 0.012));
            var dot = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xF4, 0xE0))
            };
            Canvas.SetLeft(dot, Random.Shared.NextDouble() * w);
            Canvas.SetTop(dot, Random.Shared.NextDouble() * h);
            effectCanvas.Children.Add(dot);

            var tr = new TranslateTransform();
            dot.RenderTransform = tr;
            tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, (w * 0.08) + Random.Shared.NextDouble() * (w * 0.16), TimeSpan.FromMilliseconds(880)));
            tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -(h * 0.06) - Random.Shared.NextDouble() * (h * 0.16), TimeSpan.FromMilliseconds(880)));
            dot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(880)));
        }
    }

    private static void RunAnimeAnimation(FrameworkElement newLayer, ScaleTransform newScale, SkewTransform newSkew, Canvas effectCanvas, double w, double h)
    {
        newScale.ScaleX = 1.18;
        newScale.ScaleY = 1.18;
        newSkew.AngleX = -10;
        newLayer.Opacity = 0;
        newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)));
        newScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.18, 1.0, TimeSpan.FromMilliseconds(420)) { EasingFunction = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut } });
        newScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.18, 1.0, TimeSpan.FromMilliseconds(420)) { EasingFunction = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut } });
        newSkew.BeginAnimation(SkewTransform.AngleXProperty, new DoubleAnimation(-10, 0, TimeSpan.FromMilliseconds(380)));

        for (int i = 0; i < 16; i++)
        {
            var streak = new Rectangle
            {
                Width = w * (0.45 + Random.Shared.NextDouble() * 0.4),
                Height = Math.Max(2, (h * 0.007) + Random.Shared.NextDouble() * (h * 0.011)),
                Fill = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF))
            };
            Canvas.SetLeft(streak, -w * 0.25 + Random.Shared.NextDouble() * w * 0.55);
            Canvas.SetTop(streak, Random.Shared.NextDouble() * h);
            var tg = new TransformGroup();
            var tr = new TranslateTransform();
            tg.Children.Add(tr);
            tg.Children.Add(new RotateTransform(-16));
            streak.RenderTransform = tg;
            effectCanvas.Children.Add(streak);
            tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-w * 0.15, w * 0.45, TimeSpan.FromMilliseconds(420)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            streak.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.92, 0, TimeSpan.FromMilliseconds(420)));
        }
    }

    private static void RunSlashAnimation(
        FrameworkElement newLayer,
        FrameworkElement? oldLayer,
        Canvas effectCanvas,
        double w,
        double h)
    {
        // Two crossing diagonal sword cuts: A1->B1 and A2->B2
        var a1 = new System.Windows.Point(w * 0.14, 0);
        var b1 = new System.Windows.Point(w * 0.86, h);
        var a2 = new System.Windows.Point(w * 0.82, 0);
        var b2 = new System.Windows.Point(w * 0.12, h);

        // Compute exact intersection point P of A1->B1 and A2->B2
        double denom = (a1.X - b1.X) * (a2.Y - b2.Y) - (a1.Y - b1.Y) * (a2.X - b2.X);
        var p = Math.Abs(denom) > 0.001
            ? new System.Windows.Point(
                ((a1.X * b1.Y - a1.Y * b1.X) * (a2.X - b2.X) - (a1.X - b1.X) * (a2.X * b2.Y - a2.Y * b2.X)) / denom,
                ((a1.X * b1.Y - a1.Y * b1.X) * (a2.Y - b2.Y) - (a1.Y - b1.Y) * (a2.X * b2.Y - a2.Y * b2.X)) / denom)
            : new System.Windows.Point(w * 0.5, h * 0.5);

        // Build brush of previous image so we can split it into 4 cut shards
        System.Windows.Media.Brush? oldBrush = null;
        if (oldLayer is System.Windows.Controls.Image oldImg && oldImg.Source is not null)
        {
            oldBrush = new ImageBrush(oldImg.Source)
            {
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };
        }
        else if (oldLayer is not null)
        {
            oldBrush = new VisualBrush(oldLayer)
            {
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };
        }

        if (oldBrush is not null)
        {
            // New wallpaper sits cleanly underneath while the 4 cut pieces of the old wallpaper split apart
            newLayer.Opacity = 1;

            var shardSpecs = new (System.Windows.Point[] Poly, double Dx, double Dy, double Angle)[]
            {
                // Top shard
                ([a1, a2, p], -w * 0.02, -h * 0.24, -4.5),
                // Right shard
                ([a2, new System.Windows.Point(w, 0), new System.Windows.Point(w, h), b1, p], w * 0.24, -h * 0.04, 5.5),
                // Bottom shard
                ([p, b1, b2], w * 0.02, h * 0.24, 4.5),
                // Left shard
                ([new System.Windows.Point(0, 0), a1, p, b2, new System.Windows.Point(0, h)], -w * 0.24, h * 0.04, -5.5)
            };

            var splitEase = new CubicEase { EasingMode = EasingMode.EaseOut };
            var splitStart = TimeSpan.FromMilliseconds(200);
            var splitDur = TimeSpan.FromMilliseconds(410);

            foreach (var (poly, dx, dy, angle) in shardSpecs)
            {
                var fig = new PathFigure { StartPoint = poly[0], IsClosed = true, IsFilled = true };
                for (int i = 1; i < poly.Length; i++)
                    fig.Segments.Add(new LineSegment(poly[i], true));

                // Centroid for natural rotation pivot
                double cx = poly.Average(pt => pt.X);
                double cy = poly.Average(pt => pt.Y);

                var shardRect = new Rectangle
                {
                    Width = w,
                    Height = h,
                    Fill = oldBrush,
                    Clip = new PathGeometry([fig])
                };

                var tg = new TransformGroup();
                var rot = new RotateTransform(0, cx, cy);
                var tr = new TranslateTransform();
                tg.Children.Add(rot);
                tg.Children.Add(tr);
                shardRect.RenderTransform = tg;
                effectCanvas.Children.Add(shardRect);

                tr.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(0, dx, splitDur) { BeginTime = splitStart, EasingFunction = splitEase });
                tr.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(0, dy, splitDur) { BeginTime = splitStart, EasingFunction = splitEase });
                rot.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(0, angle, splitDur) { BeginTime = splitStart, EasingFunction = splitEase });
                shardRect.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(360)) { BeginTime = TimeSpan.FromMilliseconds(250) });
            }
        }
        else
        {
            // Fallback when no previous layer is provided: slanted reveal
            newLayer.Opacity = 0;
            newLayer.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { BeginTime = TimeSpan.FromMilliseconds(140) });
        }

        // Render two rapid glowing sword slash trails across the cuts
        AddSwordSlashTrail(effectCanvas, a1, b1, Colors.Cyan, w, startDelayMs: 0, durationMs: 130);
        AddSwordSlashTrail(effectCanvas, a2, b2, Color.FromRgb(0x60, 0xD8, 0xFF), w, startDelayMs: 95, durationMs: 130);

        // Brief bright impact flash at the intersection of the two blades
        double flashSize = Math.Max(26, w * 0.045);
        var flash = new Ellipse
        {
            Width = flashSize,
            Height = flashSize,
            Opacity = 0,
            Fill = new RadialGradientBrush(
                Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x00, 0x00, 0xE5, 0xFF)),
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5)
        };
        var flashScale = new ScaleTransform(0.4, 0.4);
        flash.RenderTransform = flashScale;
        Canvas.SetLeft(flash, p.X - flashSize / 2.0);
        Canvas.SetTop(flash, p.Y - flashSize / 2.0);
        effectCanvas.Children.Add(flash);

        var flashOp = new DoubleAnimationUsingKeyFrames();
        flashOp.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        flashOp.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(165))));
        flashOp.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(380))));
        flash.BeginAnimation(UIElement.OpacityProperty, flashOp);
        flashScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.4, 2.2, TimeSpan.FromMilliseconds(240)) { BeginTime = TimeSpan.FromMilliseconds(150) });
        flashScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.4, 2.2, TimeSpan.FromMilliseconds(240)) { BeginTime = TimeSpan.FromMilliseconds(150) });
    }

    private static void AddSwordSlashTrail(
        Canvas effectCanvas,
        System.Windows.Point start,
        System.Windows.Point end,
        Color glowColor,
        double w,
        int startDelayMs,
        int durationMs)
    {
        var lineGeo = new LineGeometry(start, start);
        var blade = new System.Windows.Shapes.Path
        {
            Data = lineGeo,
            Stroke = Brushes.White,
            StrokeThickness = Math.Max(2.6, w * 0.0042),
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Opacity = 0,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = glowColor,
                BlurRadius = 16,
                ShadowDepth = 0
            }
        };
        effectCanvas.Children.Add(blade);

        var begin = TimeSpan.FromMilliseconds(startDelayMs);
        lineGeo.BeginAnimation(LineGeometry.EndPointProperty,
            new PointAnimation(start, end, TimeSpan.FromMilliseconds(durationMs))
            {
                BeginTime = begin,
                EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
            });

        var op = new DoubleAnimationUsingKeyFrames();
        op.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        op.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(begin)));
        op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(startDelayMs + durationMs + 220))));
        blade.BeginAnimation(UIElement.OpacityProperty, op);
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using OurDock.Models;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace OurDock.Services;

public static class WallpaperTransitionAnimator
{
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
        WallpaperTransitionEffect requestedEffect)
    {
        Reset(newLayer, newScale, newSkew, newTranslate, effectCanvas);
        var effect = ResolveEffect(requestedEffect);

        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        var easeInOut = new CubicEase { EasingMode = EasingMode.EaseInOut };
        int totalMs = 520;

        switch (effect)
        {
            case WallpaperTransitionEffect.Fade:
                newLayer.Opacity = 0;
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(480)) { EasingFunction = easeInOut });
                break;

            case WallpaperTransitionEffect.Slide:
                newTranslate.X = w;
                newTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(w, 0, TimeSpan.FromMilliseconds(460)) { EasingFunction = easeOut });
                break;

            case WallpaperTransitionEffect.Whip:
                newTranslate.X = w * 1.05;
                newSkew.AngleX = -22;
                newTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(w * 1.05, 0, TimeSpan.FromMilliseconds(420)) { EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut } });
                newSkew.BeginAnimation(SkewTransform.AngleXProperty, new DoubleAnimation(-22, 0, TimeSpan.FromMilliseconds(440)) { EasingFunction = easeOut });
                break;

            case WallpaperTransitionEffect.Zoom:
                newLayer.Opacity = 0;
                newScale.ScaleX = 1.24;
                newScale.ScaleY = 1.24;
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(460)) { EasingFunction = easeOut });
                newScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.24, 1.0, TimeSpan.FromMilliseconds(500)) { EasingFunction = easeOut });
                newScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.24, 1.0, TimeSpan.FromMilliseconds(500)) { EasingFunction = easeOut });
                break;

            case WallpaperTransitionEffect.Breathe:
                newLayer.Opacity = 0;
                newScale.ScaleX = 0.94;
                newScale.ScaleY = 0.94;
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(560)) { EasingFunction = easeInOut });
                newScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(600)) { EasingFunction = easeInOut });
                newScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(600)) { EasingFunction = easeInOut });
                totalMs = 620;
                break;

            case WallpaperTransitionEffect.Wrap:
                newScale.ScaleX = 0.08;
                newTranslate.X = -w * 0.35;
                newLayer.Opacity = 0.4;
                newScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.08, 1.0, TimeSpan.FromMilliseconds(480)) { EasingFunction = easeOut });
                newTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-w * 0.35, 0, TimeSpan.FromMilliseconds(480)) { EasingFunction = easeOut });
                newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.4, 1.0, TimeSpan.FromMilliseconds(360)));
                break;

            case WallpaperTransitionEffect.Circle:
            {
                double maxR = Math.Sqrt(w * w + h * h) * 0.55;
                var clip = new EllipseGeometry(new System.Windows.Point(w / 2.0, h / 2.0), 6, 6);
                newLayer.Clip = clip;
                clip.BeginAnimation(EllipseGeometry.RadiusXProperty, new DoubleAnimation(6, maxR, TimeSpan.FromMilliseconds(520)) { EasingFunction = easeInOut });
                clip.BeginAnimation(EllipseGeometry.RadiusYProperty, new DoubleAnimation(6, maxR, TimeSpan.FromMilliseconds(520)) { EasingFunction = easeInOut });
                break;
            }

            case WallpaperTransitionEffect.Ink:
            {
                double maxR = Math.Sqrt(w * w + h * h) * 0.65;
                var g1 = new EllipseGeometry(new System.Windows.Point(w * 0.35, h * 0.45), 6, 6);
                var g2 = new EllipseGeometry(new System.Windows.Point(w * 0.68, h * 0.52), 6, 6);
                var g3 = new EllipseGeometry(new System.Windows.Point(w * 0.50, h * 0.35), 6, 6);
                var group = new GeometryGroup();
                group.Children.Add(g1);
                group.Children.Add(g2);
                group.Children.Add(g3);
                newLayer.Clip = group;

                var inkEase = new QuinticEase { EasingMode = EasingMode.EaseOut };
                g1.BeginAnimation(EllipseGeometry.RadiusXProperty, new DoubleAnimation(6, maxR, TimeSpan.FromMilliseconds(540)) { EasingFunction = inkEase });
                g1.BeginAnimation(EllipseGeometry.RadiusYProperty, new DoubleAnimation(6, maxR, TimeSpan.FromMilliseconds(540)) { EasingFunction = inkEase });
                g2.BeginAnimation(EllipseGeometry.RadiusXProperty, new DoubleAnimation(6, maxR, TimeSpan.FromMilliseconds(580)) { BeginTime = TimeSpan.FromMilliseconds(60), EasingFunction = inkEase });
                g2.BeginAnimation(EllipseGeometry.RadiusYProperty, new DoubleAnimation(6, maxR, TimeSpan.FromMilliseconds(580)) { BeginTime = TimeSpan.FromMilliseconds(60), EasingFunction = inkEase });
                g3.BeginAnimation(EllipseGeometry.RadiusXProperty, new DoubleAnimation(6, maxR, TimeSpan.FromMilliseconds(560)) { BeginTime = TimeSpan.FromMilliseconds(30), EasingFunction = inkEase });
                g3.BeginAnimation(EllipseGeometry.RadiusYProperty, new DoubleAnimation(6, maxR, TimeSpan.FromMilliseconds(560)) { BeginTime = TimeSpan.FromMilliseconds(30), EasingFunction = inkEase });
                totalMs = 640;
                break;
            }

            case WallpaperTransitionEffect.Flow:
            {
                var stop1 = new GradientStop(Colors.White, -0.3);
                var stop2 = new GradientStop(Colors.Transparent, -0.05);
                var mask = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(1, 0.4) };
                mask.GradientStops.Add(stop1);
                mask.GradientStops.Add(stop2);
                newLayer.OpacityMask = mask;
                stop1.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(-0.3, 1.15, TimeSpan.FromMilliseconds(520)) { EasingFunction = easeInOut });
                stop2.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(-0.05, 1.4, TimeSpan.FromMilliseconds(520)) { EasingFunction = easeInOut });
                break;
            }

            case WallpaperTransitionEffect.Glitch:
                RunGlitchAnimation(newLayer, newTranslate, effectCanvas, w, h);
                break;

            case WallpaperTransitionEffect.Burn:
                RunBurnAnimation(newLayer, effectCanvas, w, h);
                totalMs = 700;
                break;

            case WallpaperTransitionEffect.Freeze:
                RunFreezeAnimation(newLayer, effectCanvas, w, h);
                totalMs = 700;
                break;

            case WallpaperTransitionEffect.Dust:
                RunDustAnimation(newLayer, effectCanvas, w, h);
                break;

            case WallpaperTransitionEffect.Anime:
                RunAnimeAnimation(newLayer, newScale, newSkew, effectCanvas, w, h);
                break;

            case WallpaperTransitionEffect.Slash:
                RunSlashAnimation(newLayer, effectCanvas, w, h);
                break;
        }

        return totalMs;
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

        for (int i = 0; i < 8; i++)
        {
            var bar = new Rectangle
            {
                Width = w * (0.25 + Random.Shared.NextDouble() * 0.65),
                Height = Math.Max(3, (h * 0.015) + Random.Shared.NextDouble() * (h * 0.03)),
                Fill = new SolidColorBrush(i % 2 == 0
                    ? Color.FromArgb(0xA0, 0x00, 0xF0, 0xFF)
                    : Color.FromArgb(0xA0, 0xFF, 0x2A, 0x6D))
            };
            Canvas.SetLeft(bar, Random.Shared.NextDouble() * w * 0.35);
            Canvas.SetTop(bar, Random.Shared.NextDouble() * h);
            effectCanvas.Children.Add(bar);
            bar.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(320 + i * 20)));
        }
    }

    private static void RunBurnAnimation(FrameworkElement newLayer, Canvas effectCanvas, double w, double h)
    {
        double maxR = Math.Sqrt(w * w + h * h) * 0.72;
        var easeBurn = new CubicEase { EasingMode = EasingMode.EaseInOut };

        // Irregular multi-center burn hole revealing new wallpaper
        var c1 = new System.Windows.Point(w * 0.48, h * 0.52);
        var c2 = new System.Windows.Point(w * 0.34, h * 0.42);
        var c3 = new System.Windows.Point(w * 0.62, h * 0.46);
        var b1 = new EllipseGeometry(c1, 4, 4);
        var b2 = new EllipseGeometry(c2, 4, 4);
        var b3 = new EllipseGeometry(c3, 4, 4);
        var burnClip = new GeometryGroup();
        burnClip.Children.Add(b1);
        burnClip.Children.Add(b2);
        burnClip.Children.Add(b3);
        newLayer.Clip = burnClip;

        b1.BeginAnimation(EllipseGeometry.RadiusXProperty, new DoubleAnimation(4, maxR, TimeSpan.FromMilliseconds(600)) { EasingFunction = easeBurn });
        b1.BeginAnimation(EllipseGeometry.RadiusYProperty, new DoubleAnimation(4, maxR, TimeSpan.FromMilliseconds(600)) { EasingFunction = easeBurn });
        b2.BeginAnimation(EllipseGeometry.RadiusXProperty, new DoubleAnimation(4, maxR, TimeSpan.FromMilliseconds(620)) { BeginTime = TimeSpan.FromMilliseconds(45), EasingFunction = easeBurn });
        b2.BeginAnimation(EllipseGeometry.RadiusYProperty, new DoubleAnimation(4, maxR, TimeSpan.FromMilliseconds(620)) { BeginTime = TimeSpan.FromMilliseconds(45), EasingFunction = easeBurn });
        b3.BeginAnimation(EllipseGeometry.RadiusXProperty, new DoubleAnimation(4, maxR, TimeSpan.FromMilliseconds(620)) { BeginTime = TimeSpan.FromMilliseconds(70), EasingFunction = easeBurn });
        b3.BeginAnimation(EllipseGeometry.RadiusYProperty, new DoubleAnimation(4, maxR, TimeSpan.FromMilliseconds(620)) { BeginTime = TimeSpan.FromMilliseconds(70), EasingFunction = easeBurn });

        // Glowing ember & charred rim tracking the burn edge
        var emberBrush = new LinearGradientBrush(
            Color.FromRgb(0xFF, 0xD5, 0x4F),
            Color.FromRgb(0xFF, 0x45, 0x00),
            45);
        var emberRing = new Ellipse
        {
            Width = 16,
            Height = 16,
            Stroke = emberBrush,
            StrokeThickness = Math.Max(4, w * 0.012),
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Color.FromRgb(0xFF, 0x57, 0x22),
                BlurRadius = 18,
                ShadowDepth = 0
            }
        };
        Canvas.SetLeft(emberRing, c1.X - 8);
        Canvas.SetTop(emberRing, c1.Y - 8);
        var ringScale = new ScaleTransform(1, 1);
        emberRing.RenderTransform = ringScale;
        effectCanvas.Children.Add(emberRing);

        double targetScale = (maxR * 2.0) / 16.0;
        ringScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, targetScale, TimeSpan.FromMilliseconds(600)) { EasingFunction = easeBurn });
        ringScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, targetScale, TimeSpan.FromMilliseconds(600)) { EasingFunction = easeBurn });
        emberRing.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(640)) { BeginTime = TimeSpan.FromMilliseconds(100) });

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
        // Phase 1 (0-230ms): Crystallize over old wallpaper, then shatter at 230ms to reveal new wallpaper
        newLayer.Opacity = 0;
        var revealAnim = new DoubleAnimationUsingKeyFrames();
        revealAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        revealAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(240))));
        newLayer.BeginAnimation(UIElement.OpacityProperty, revealAnim);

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
        newLayer.Opacity = 0;
        newLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(480)));

        for (int i = 0; i < 24; i++)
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
            tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, (w * 0.06) + Random.Shared.NextDouble() * (w * 0.14), TimeSpan.FromMilliseconds(500)));
            tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -(h * 0.05) - Random.Shared.NextDouble() * (h * 0.14), TimeSpan.FromMilliseconds(500)));
            dot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(500)));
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

        for (int i = 0; i < 12; i++)
        {
            var streak = new Rectangle
            {
                Width = w * 0.6,
                Height = Math.Max(2, (h * 0.008) + Random.Shared.NextDouble() * (h * 0.012)),
                Fill = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)),
                RenderTransform = new RotateTransform(-16)
            };
            Canvas.SetLeft(streak, -w * 0.2 + Random.Shared.NextDouble() * w * 0.6);
            Canvas.SetTop(streak, Random.Shared.NextDouble() * h);
            effectCanvas.Children.Add(streak);
            streak.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(380)));
        }
    }

    private static void RunSlashAnimation(FrameworkElement newLayer, Canvas effectCanvas, double w, double h)
    {
        var clip = new RectangleGeometry(new Rect(0, 0, 0, h));
        newLayer.Clip = clip;
        clip.BeginAnimation(RectangleGeometry.RectProperty,
            new RectAnimation(new Rect(0, 0, 0, h), new Rect(0, 0, w, h), TimeSpan.FromMilliseconds(380))
            {
                EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
            });

        var slashLine = new Line
        {
            X1 = 0,
            Y1 = h,
            X2 = w * 0.25,
            Y2 = 0,
            Stroke = Brushes.White,
            StrokeThickness = Math.Max(2.5, w * 0.004),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Cyan,
                BlurRadius = 14,
                ShadowDepth = 0
            }
        };
        effectCanvas.Children.Add(slashLine);
        var tr = new TranslateTransform(-w * 0.25, 0);
        slashLine.RenderTransform = tr;
        tr.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-w * 0.25, w * 1.1, TimeSpan.FromMilliseconds(380))
            {
                EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
            });
        slashLine.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(450)));
    }
}

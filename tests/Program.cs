using System.ComponentModel;
using System.Diagnostics;
using JesusKpekpes.Setup;

const int sr = 48_000;

static float[][] Empty(int length) => Enumerable.Range(0, 8).Select(_ => new float[length]).ToArray();

static float Energy(float[] data, int start, int count)
{
    double sum = 0;
    for (var i = start; i < start + count; i++) sum += data[i] * data[i];
    return (float)(sum / count);
}

static void Check(bool ok, string message)
{
    if (ok) return;
    Console.Error.WriteLine(message);
    Environment.Exit(1);
}

RestWatchTests.Run(Check);
#if STICK_CENTRE_B
StickCentreTests.RunReadOnly(Check);
#endif
#if STICK_CENTRE_C
StickCentreTests.RunLive(Check);
StickCentreTests.RunCalibration(Check);
StickCentreTests.RunSave(Check);
StickCentreTests.RunGameSafety(Check);
#endif

var click = Empty(4000);
for (var i = 2000; i < 2120; i++)
{
    var env = MathF.Sin((i - 2000) / 120f * MathF.PI);
    click[Engine.Sl][i] = MathF.Sin(2 * MathF.PI * 3200 * i / sr) * 0.25f * env;
}
var steady = Empty(sr);
for (var i = 0; i < sr; i++) steady[Engine.Sl][i] = MathF.Sin(2 * MathF.PI * 3200 * i / sr) * 0.25f;

var clickLeft = new float[4000];
var clickRight = new float[4000];
new Engine(sr).Process(click, clickLeft, clickRight);
var steadyLeft = new float[sr];
var steadyRight = new float[sr];
new Engine(sr).Process(steady, steadyLeft, steadyRight);
var clickGain = Energy(clickLeft, 2000, 300) / Energy(click[Engine.Sl], 2000, 300);
var steadyGain = Energy(steadyLeft, sr - 2000, 2000) / Energy(steady[Engine.Sl], sr - 2000, 2000);
Check(clickGain > steadyGain * 1.2f, $"step {clickGain} should beat the steady tone {steadyGain}");
Check(steadyGain < 1f, $"a steady tone should sit under the input, got {steadyGain}");

var step = Empty(1500);
for (var i = 400; i < 520; i++)
{
    var env = MathF.Sin((i - 400) / 120f * MathF.PI);
    step[Engine.Sl][i] = MathF.Sin(2 * MathF.PI * 3200 * i / sr) * 0.3f * env;
}
var withGun = step.Select(row => (float[])row.Clone()).ToArray();
for (var i = 400; i < 900; i++) withGun[Engine.L][i] = MathF.Sin(2 * MathF.PI * 90 * i / sr) * 0.95f;
var alone = new float[1500];
var beside = new float[1500];
new Engine(sr).Process(step, alone, new float[1500]);
new Engine(sr).Process(withGun, beside, new float[1500]);
var aloneEnergy = Energy(alone, 400, 300);
var besideEnergy = Energy(beside, 400, 300);
Check(besideEnergy > aloneEnergy * 0.85f, $"side step fell from {aloneEnergy} to {besideEnergy}");

var quiet = Empty(sr);
var loud = Empty(sr);
for (var i = 0; i < sr; i++)
{
    quiet[Engine.L][i] = MathF.Sin(2 * MathF.PI * 200 * i / sr) * 0.01f;
    loud[Engine.L][i] = MathF.Sin(2 * MathF.PI * 200 * i / sr) * 0.6f;
}
var quietOut = new float[sr];
var loudOut = new float[sr];
new Engine(sr).Process(quiet, quietOut, new float[sr]);
new Engine(sr).Process(loud, loudOut, new float[sr]);
var quietGain = Energy(quietOut, sr - 4000, 4000) / Energy(quiet[Engine.L], sr - 4000, 4000);
var loudGain = Energy(loudOut, sr - 4000, 4000) / Energy(loud[Engine.L], sr - 4000, 4000);
Check(quietGain > loudGain, $"quiet gain {quietGain} should be above loud gain {loudGain}");

var center = Empty(2000);
for (var i = 800; i < 920; i++)
{
    var env = MathF.Sin((i - 800) / 120f * MathF.PI);
    center[Engine.C][i] = MathF.Sin(2 * MathF.PI * 3200 * i / sr) * 0.3f * env;
}
var centerLeft = new float[2000];
new Engine(sr).Process(center, centerLeft, new float[2000]);
Check(Energy(centerLeft, 800, 300) > Energy(center[Engine.C], 800, 300) * 0.2f, "a centre step must still be heard");

var endpoint = "{0.0.0.00000000}.{11111111-2222-3333-4444-555555555555}";
var drop = new MixPlan(Preset.Drop, Route.Stereo, 100, 80, endpoint);
var well = new MixPlan(Preset.Well, Route.Stereo, 100, 100, endpoint);
var text = Mix.Config(drop);
Check(text.Contains("Device: {11111111-2222-3333-4444-555555555555}"), "the headphone line must be the fixed id");
Check(!text.Contains("0.0.0.00000000"), "the headphone line must not be the Windows display name");
Check(text.Contains("Channel: L R"), "stereo config must filter left and right");
Check(!text.Contains("SL SR"), "stereo config must not depend on surround speakers");
var last = text.Split("Channel: ").Last();
Check(last.StartsWith("all"), "config must reset the channel at the end");
Check(text.TrimEnd().EndsWith("Device: all"), "the file must release the headphones so the next setup is not trapped on them");
Check(Mix.Switch(true, @"C:\Program Files\EqualizerAPO\config\jesus-kpekpes\on.txt") == "Include: C:\\Program Files\\EqualizerAPO\\config\\jesus-kpekpes\\on.txt\r\n", "the switch must name the filter file in full");
Check(text.Contains('.') && !text.Contains(",0 dB"), "gains must use a decimal point");
var preamp = Mix.PreampDb(well);
Check(preamp < -1f, $"stereo preamp {preamp} must hold the hottest band to -1 dB");
var surroundPlan = new MixPlan(Preset.Drop, Route.Surround, 100, 100, endpoint);
var surround = Mix.Config(surroundPlan);
Check(surround.Contains("Copy: L=L+0.5*C+0.25*SL+0.14*RL R=R+0.5*C+0.25*SR+0.14*RR"), "7.1 must keep the centre and sit the surround low");
var copyAt = surround.IndexOf("Copy:", StringComparison.Ordinal);
var muteAt = surround.IndexOf("Channel: C LFE", StringComparison.Ordinal);
Check(copyAt >= 0 && muteAt > copyAt, "the centre is copied before it is muted");
var deviceLine = "Realtek(R) Audio Headphones {11111111-2222-3333-4444-555555555555}";
Check(Mix.DeviceMatches(Mix.DeviceSelector(endpoint), deviceLine), "the fixed id must match Equalizer APO's device string");
Check(!Mix.DeviceMatches("Headphones (Realtek(R) Audio)", deviceLine), "the Windows display name must not be treated as a match");
Check(Mix.Switch(false) == "", "off must not include the filter file");
var withPlugin = Mix.Config(well, @"C:\Games\JesusKpekpesTune.dll");
Check(withPlugin.Contains("VSTPlugin: Library \"C:\\Games\\JesusKpekpesTune.dll\""), "our plugin must be named when the file is present");
Check(withPlugin.Contains("Preamp: 0.0 dB"), "Safe must not add level on top of the plugin");
Check(!withPlugin.Contains(" Loud "), "Safe must not turn the cinema stage on");
var loudPlugin = Mix.Config(well with { Level = Level.Loud }, @"C:\Games\JesusKpekpesTune.dll");
Check(loudPlugin.Contains(" Loud 1.00"), "Loud must tell the plugin the cinema amount");
Check(loudPlugin.Contains("Preamp: 0.0 dB\r\nDevice: all"), "stereo Loud lets the plugin hold the ceiling");
var balancedPlugin = Mix.Config(well with { Level = Level.Balanced }, @"C:\Games\JesusKpekpesTune.dll");
Check(balancedPlugin.Contains(" Loud 0.67"), "Balanced is the usual cinema level");
Check(balancedPlugin.Contains("Preamp: 0.0 dB\r\nDevice: all"), "stereo Balanced lets the plugin hold the ceiling");
Check(!Mix.Config(well with { Level = Level.Loud }).Contains(" Loud "), "without the plugin the cinema stage is not written");
var surroundLoud = Mix.Config(surroundPlan with { Level = Level.Loud }, @"C:\Games\JesusKpekpesTune.dll");
Check(surroundLoud.Contains(" Loud 1.00"), "surround Loud still names the plugin amount");
Check(surroundLoud.Contains("Preamp: -3.0 dB\r\nDevice: all"), "surround keeps a little room after the fold");
Check(!Mix.Config(well).Contains("VSTPlugin"), "the equalizer file stays plain when the plugin was not built");
var restored = Mix.StripInclude("Preamp: 0 dB\r\nInclude: jesus-kpekpes\\switch.txt\r\nInclude: rara.txt\r\n");
Check(restored.Contains("rara.txt") && !restored.Contains("jesus-kpekpes"), "turn off must remove only this tune");
Check(Mix.Conflicts("Include: HeSuVi").Contains("HeSuVi"), "HeSuVi should be noticed");
Check(Mix.Conflicts("RaraSuppression").Contains("Rara"), "Rara should be noticed");
Check(!Mix.Conflicts("Ferrara headphones").Contains("Rara"), "an unrelated word must not count as Rara");
Check(Mix.Conflicts("Convolution: hall.wav").Contains("Convolution"), "a convolution line must be noticed");
Check(Mix.Conflicts("VSTPlugin: Library \"Other.dll\"").Contains("VST plugin"), "another plugin must be noticed");
Check(!Mix.Conflicts("VSTPlugin: Library \"JesusKpekpesTune.dll\"").Contains("VST plugin"), "our own plugin is not a conflict");
Check(!Mix.Conflicts("peaceful morning").Contains("Peace"), "peaceful is not Peace");

var tone = new float[sr];
var low = new float[sr];
for (var i = 0; i < sr; i++)
{
    tone[i] = MathF.Sin(2 * MathF.PI * 3400 * i / sr);
    low[i] = MathF.Sin(2 * MathF.PI * 100 * i / sr);
}
var dry = (float[])tone.Clone();
var dryLow = (float[])low.Clone();
var toneR = (float[])tone.Clone();
var lowR = (float[])low.Clone();
Mix.Process(well, tone, toneR);
Mix.Process(well, low, lowR);
var stepBand = Energy(tone, sr - 4000, 4000);
var dryBand = Energy(dry, sr - 4000, 4000);
var roomBand = Energy(low, sr - 4000, 4000);
var ceiling = MathF.Pow(10f, -1f / 20f);
var peak = 0f;
for (var i = sr / 2; i < sr; i++) peak = MathF.Max(peak, MathF.Abs(tone[i]));
Check(peak <= ceiling * 1.08f, $"a full-scale step band peaked at {peak}, above -1 dB");
Check(roomBand < Energy(dryLow, sr - 4000, 4000), "the low rumble must be turned down");
Check(stepBand < dryBand, "a full-scale tone in the gun band must not be raised");

var centerOnly = new float[sr];
var silent = new float[sr];
for (var i = 0; i < sr; i++) centerOnly[i] = MathF.Sin(2 * MathF.PI * 1000 * i / sr) * 0.4f;
var foldedL = new float[sr];
var foldedR = new float[sr];
Mix.Process(surroundPlan, foldedL, foldedR, silent, silent, centerOnly);
Check(Energy(foldedL, sr - 4000, 4000) > 0.0001f, "a centre sound must still be heard after the 7.1 fold");

var crack = new float[800];
var crackR = new float[800];
var crackDry = new float[800];
for (var i = 80; i < 200; i++)
{
    var env = MathF.Sin((i - 80) / 120f * MathF.PI);
    crack[i] = crackR[i] = crackDry[i] = MathF.Sin(2 * MathF.PI * 3400 * i / sr) * 0.2f * env;
}
Mix.Process(well, crack, crackR);
Check(Energy(crack, 80, 200) > Energy(crackDry, 80, 200) * 0.5f, "a quiet crack in the step band must not be deleted");

static void Burst(float[] data, int at, float hz, float amp)
{
    var len = (int)(sr * 0.032f);
    for (var i = 0; i < len && at + i < data.Length; i++)
        data[at + i] += MathF.Sin(2 * MathF.PI * hz * (at + i) / sr) * amp * MathF.Sin(i / (float)len * MathF.PI);
}

static float Band(float[] data, float hz, int start, int count)
{
    var w0 = 2 * MathF.PI * hz / sr;
    var alpha = MathF.Sin(w0) / (2 * 1.2f);
    var cos = MathF.Cos(w0);
    var a0 = 1 + alpha;
    var b0 = alpha / a0;
    var b2 = -alpha / a0;
    var a1 = (-2 * cos) / a0;
    var a2 = (1 - alpha) / a0;
    float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
    double sum = 0;
    var end = Math.Min(data.Length, start + count);
    for (var i = 0; i < end; i++)
    {
        var y = b0 * data[i] + b2 * x2 - a1 * y1 - a2 * y2;
        x2 = x1;
        x1 = data[i];
        y2 = y1;
        y1 = y;
        if (i >= start) sum += y * y;
    }
    return (float)(sum / count);
}

var scene = sr;
var stepAtSample = (int)(sr * 0.35f);
var cleanL = new float[scene];
var cleanR = new float[scene];
Burst(cleanL, stepAtSample, 180, 0.03f);
var cleanDry = (float[])cleanL.Clone();
var cleanDryR = (float[])cleanR.Clone();
Suppress.Apply(cleanL, cleanR, sr);
var window = (int)(sr * 0.06f);
var tunedStep = Band(cleanL, 180, stepAtSample, window);
var dryStep = Band(cleanDry, 180, stepAtSample, window);
Check(tunedStep > dryStep * 1.4f, $"a quiet foot should come up, got {tunedStep / dryStep}");

var gunAt = (int)(sr * 0.55f);
var gunL = (float[])cleanDry.Clone();
var gunR = (float[])cleanDryR.Clone();
for (var i = 0; i < (int)(sr * 0.08f); i++)
{
    var env = MathF.Exp(-i / (sr * 0.04f));
    gunL[gunAt + i] += MathF.Sin(2 * MathF.PI * 90 * (gunAt + i) / sr) * 0.85f * env;
    gunR[gunAt + i] += MathF.Sin(2 * MathF.PI * 90 * (gunAt + i) / sr) * 0.85f * env;
}
var after = gunAt + (int)(sr * 0.05f);
Burst(gunL, after, 180, 0.03f);
var gunDry = (float[])gunL.Clone();
Suppress.Apply(gunL, gunR, sr);
var kept = Band(gunL, 180, after, window) / tunedStep;
var keptDry = Band(gunL, 180, after, window) / Band(gunDry, 180, after, window);
Check(keptDry > 2f, $"a step after a loud low impact must stay louder than the unprocessed step, {keptDry}");
Check(kept > 0.6f, $"a step after a loud low impact must not collapse against an isolated step, kept {kept}");

var leftStep = new float[scene];
var rightSilent = new float[scene];
Burst(leftStep, stepAtSample, 180, 0.03f);
Suppress.Apply(leftStep, rightSilent, sr);
var leftBand = Band(leftStep, 180, stepAtSample, window);
var rightBand = Band(rightSilent, 180, stepAtSample, window);
Check(rightBand < leftBand * 0.001f, "a foot on the left was copied to the right");

var farL = new float[scene];
var farR = new float[scene];
var nearL = new float[scene];
var nearR = new float[scene];
Burst(farL, stepAtSample, 180, 0.02f);
Burst(nearL, stepAtSample, 180, 0.06f);
var farDry = Band((float[])farL.Clone(), 180, stepAtSample, window);
var nearDry = Band((float[])nearL.Clone(), 180, stepAtSample, window);
Suppress.Apply(farL, farR, sr);
Suppress.Apply(nearL, nearR, sr);
var dryDistance = nearDry / farDry;
var tunedDistance = Band(nearL, 180, stepAtSample, window) / Band(farL, 180, stepAtSample, window);
Check(tunedDistance > dryDistance * 0.7f, $"near and far steps collapsed, {tunedDistance} vs dry {dryDistance}");

var hotPeak = 0f;
for (var i = 0; i < gunL.Length; i++) hotPeak = MathF.Max(hotPeak, MathF.Max(MathF.Abs(gunL[i]), MathF.Abs(gunR[i])));
Check(hotPeak <= 1f, $"the shot clipped at {hotPeak}");

Check(CodProfile.CapUnderRefresh(200) == 199, "200 Hz caps at 199, not on the ceiling");
Check(CodProfile.CapUnderRefresh(144) == 143, "144 Hz caps at 143");
Check(CodProfile.CapUnderRefresh(0) == 0, "an unknown rate must not invent a cap");
Check(CodProfile.CapUnderRefresh(30) == 0, "a rate under 60 is not used");
var gameFile = "NvidiaReflex@0;33761;11445 = Enabled // one of Disabled, Enabled, Enabled + boost\n"
    + "CapFps@0;57752;20945 = false\n"
    + "MaxFpsInGame@0;13305;58861 = 0 // 30 to 300\n"
    + "ResolutionMultiplier@0;64786;30730 = 100 // 0 to 200\n";
var capped = CodProfile.Plan(gameFile, CodProfile.Chosen(false, 200));
Check(capped.NewText.Contains("= Enabled + boost //"), "reflex becomes on + boost and keeps the game's comment");
Check(capped.NewText.Contains("CapFps@0;57752;20945 = true"), "the cap switch is turned on");
Check(capped.NewText.Contains("MaxFpsInGame@0;13305;58861 = 199 //"), "200 Hz writes 199");
Check(capped.NewText.Contains("ResolutionMultiplier@0;64786;30730 = 100"), "render scale is not changed with the cap");
var open = CodProfile.Plan(gameFile, CodProfile.Chosen(false, 0));
Check(open.NewText.Contains("MaxFpsInGame@0;13305;58861 = 0"), "no monitor rate leaves the cap number");

{
    string Players(string root, string options)
    {
        var dir = Path.Combine(root, "Call of Duty", "players");
        Directory.CreateDirectory(dir);
        if (options is not null) File.WriteAllText(Path.Combine(dir, "options.3.cod24.cst"), options);
        return dir;
    }
    var previousRoots = CodProfile.DocumentRootsOverride;
    try
    {
        var onlyLocal = Path.Combine(Path.GetTempPath(), "cod-local-" + Guid.NewGuid().ToString("N"));
        CodProfile.DocumentRootsOverride = () => [onlyLocal];
        var localPlayers = Players(onlyLocal, "CapFps@0 = false\n");
        var localChoice = CodProfile.ChoosePlayersFolder(CodProfile.Inspect(CodProfile.DocumentRoots()));
        Check(localChoice.Path == Path.GetFullPath(localPlayers), "a local-only players folder is used");

        var onlyCloud = Path.Combine(Path.GetTempPath(), "cod-cloud-" + Guid.NewGuid().ToString("N"));
        CodProfile.DocumentRootsOverride = () => [onlyCloud];
        var cloudPlayers = Players(onlyCloud, "CapFps@0 = false\n");
        var cloudChoice = CodProfile.ChoosePlayersFolder(CodProfile.Inspect(CodProfile.DocumentRoots()));
        Check(cloudChoice.Path == Path.GetFullPath(cloudPlayers), "a OneDrive-only players folder is used");

        var bothA = Path.Combine(Path.GetTempPath(), "cod-both-a-" + Guid.NewGuid().ToString("N"));
        var bothB = Path.Combine(Path.GetTempPath(), "cod-both-b-" + Guid.NewGuid().ToString("N"));
        CodProfile.DocumentRootsOverride = () => [bothA, bothB];
        Players(bothA, "same\n");
        Players(bothB, "same\n");
        var same = CodProfile.ChoosePlayersFolder(CodProfile.Inspect(CodProfile.DocumentRoots()));
        Check(same.Path is null && same.Reason.Contains("same options", StringComparison.Ordinal),
            "two identical players folders are not edited: " + same.Reason);
        File.WriteAllText(Path.Combine(bothB, "Call of Duty", "players", "options.3.cod24.cst"), "different\n");
        var conflict = CodProfile.ChoosePlayersFolder(CodProfile.Inspect(CodProfile.DocumentRoots()));
        Check(conflict.Path is null && conflict.Reason.Contains("disagree", StringComparison.Ordinal),
            "two different players folders are not edited: " + conflict.Reason);

        var empty = Path.Combine(Path.GetTempPath(), "cod-none-" + Guid.NewGuid().ToString("N"));
        CodProfile.DocumentRootsOverride = () => [empty];
        Directory.CreateDirectory(empty);
        var none = CodProfile.ChoosePlayersFolder(CodProfile.Inspect(CodProfile.DocumentRoots()));
        Check(none.Path is null, "no players folder means nothing is edited");
        Directory.CreateDirectory(Path.Combine(empty, "Call of Duty", "players"));
        var noFile = CodProfile.ChoosePlayersFolder(CodProfile.Inspect(CodProfile.DocumentRoots()));
        Check(noFile.Path is null, "a players folder with no options file is not edited");
        CodProfile.DocumentRootsOverride = () => [bothA, bothB];
        var shown = CodProfile.EditingBlocked();
        Check(shown is not null && shown.Contains("disagree", StringComparison.Ordinal) && !shown.Contains("was not found", StringComparison.OrdinalIgnoreCase),
            "two folders are described as a conflict, not as a missing file: " + shown);
        CodProfile.DocumentRootsOverride = () => [onlyLocal];
        Check(CodProfile.EditingBlocked() is null, "one players folder is not blocked");
        CodProfile.DocumentRootsOverride = () => [empty];
        var missing = CodProfile.EditingBlocked();
        Check(missing is not null && missing.Contains("Nothing was changed", StringComparison.Ordinal),
            "a missing folder says nothing was changed: " + missing);
    }
    finally
    {
        CodProfile.DocumentRootsOverride = previousRoots;
    }
}
Check(open.NewText.Contains("= Enabled + boost"), "boost is still set when the rate is unknown");

// ---- Linked foot lift: the gap between the ears is kept and nothing is turned down ----
{
    const int rate = 48000;
    double Db(float[] x, int from, int to) { double s = 0; for (var i = from; i < to; i++) s += (double)x[i] * x[i]; return 10 * Math.Log10(s / (to - from) + 1e-20); }
    foreach (var levelDb in new[] { -35.0, -30.0, -20.0, -12.0, -6.0 })
    {
        var aL = (float)(Math.Pow(10, levelDb / 20) * Math.Sqrt(2));
        var aR = (float)(aL * Math.Pow(10, -15.0 / 20));
        var left = new float[rate]; var right = new float[rate];
        var inL = new float[rate]; var inR = new float[rate];
        for (var i = 0; i < rate; i++)
        {
            var wave = MathF.Sin(2 * MathF.PI * 180 * i / rate);
            inL[i] = left[i] = wave * aL;
            inR[i] = right[i] = wave * aR;
        }
        TuneEngine.CompressLinked([left, right], rate);
        var gapIn = Db(inL, rate / 2, rate) - Db(inR, rate / 2, rate);
        var gapOut = Db(left, rate / 2, rate) - Db(right, rate / 2, rate);
        Check(Math.Abs(gapOut - gapIn) < 0.1, $"{levelDb} dBFS: the gap between the ears must stay {gapIn:0.00}, got {gapOut:0.00}");
        Check(Db(left, rate / 2, rate) >= Db(inL, rate / 2, rate) - 0.05, $"{levelDb} dBFS: the louder ear must not be turned down");
    Check(Db(right, rate / 2, rate) >= Db(inR, rate / 2, rate) - 0.05, $"{levelDb} dBFS: the quieter ear must not be turned down");
        if (levelDb <= -30)
            Check(Db(left, rate / 2, rate) - Db(inL, rate / 2, rate) > 9.0, $"{levelDb} dBFS: a quiet foot should be lifted by about 10 dB");
    }
    var hush = new float[rate];
    TuneEngine.CompressLinked([hush], rate);
    Check(hush.All(v => v == 0f), "silence must stay silence");
}

// ---- Classic step tick: a quiet hit at 3.4 kHz is lifted, a steady tone is not, a loud gun switches it off ----
{
    const int rate = 48000;
    float E(float[] x, int from, int count) { double t = 0; for (var i = from; i < from + count; i++) t += (double)x[i] * x[i]; return (float)t; }
    var steadyTick = new float[rate];
    for (var i = 0; i < rate; i++) steadyTick[i] = MathF.Sin(2 * MathF.PI * 3400 * i / rate) * 0.03f;
    var steadyDry = (float[])steadyTick.Clone();
    TuneEngine.CompressLinked([steadyTick, new float[rate]], rate);
    var steadyTickGain = E(steadyTick, rate - rate / 5, rate / 5) / E(steadyDry, rate - rate / 5, rate / 5);
    Check(steadyTickGain > 0.9f && steadyTickGain < 1.1f, $"a steady 3.4 kHz tone must not be lifted, gain {steadyTickGain}");

    var at = rate / 3;
    var len = (int)(rate * 0.032f);
    var hitL = new float[rate];
    for (var i = 0; i < len; i++) hitL[at + i] = MathF.Sin(2 * MathF.PI * 3400 * (at + i) / rate) * 0.01f * MathF.Sin(i / (float)len * MathF.PI);
    var hitDry = (float[])hitL.Clone();
    var underGun = (float[])hitL.Clone();
    TuneEngine.CompressLinked([hitL, new float[rate]], rate);
    var tickHitGain = E(hitL, at, len) / E(hitDry, at, len);
    Check(tickHitGain > 2f, $"a quiet step tick should come up, gain {tickHitGain}");

    var gunEar = new float[rate];
    for (var i = 0; i < rate; i++) gunEar[i] = MathF.Sin(2 * MathF.PI * 1400 * i / rate) * 0.9f;
    TuneEngine.CompressLinked([underGun, gunEar], rate);
    var guardedGain = E(underGun, at, len) / E(hitDry, at, len);
    Check(guardedGain < tickHitGain * 0.6f, $"while a gun is loud the tick must not be lifted, {guardedGain} vs {tickHitGain}");

    var leftTick = new float[rate];
    var rightTick = new float[rate];
    for (var i = 0; i < len; i++)
    {
        var w = MathF.Sin(2 * MathF.PI * 3400 * (at + i) / rate) * 0.01f * MathF.Sin(i / (float)len * MathF.PI);
        leftTick[at + i] = w;
        rightTick[at + i] = w * MathF.Pow(10f, -12f / 20f);
    }
    var gapDryTick = 10 * MathF.Log10(E(leftTick, at, len) / E(rightTick, at, len));
    TuneEngine.CompressLinked([leftTick, rightTick], rate);
    var gapWetTick = 10 * MathF.Log10(E(leftTick, at, len) / E(rightTick, at, len));
    Check(MathF.Abs(gapWetTick - gapDryTick) < 0.5f, $"the tick lift must keep the {gapDryTick:0.00} dB gap between the ears, got {gapWetTick:0.00}");

    var dropText = Mix.Config(new MixPlan(Preset.Drop, Route.Stereo, 100, 80, "x"));
    Check(dropText.Contains("Fc 3400 Hz Gain 3.0 dB"), "Drop raises the shoe grit at 3.4 kHz");
    Check(dropText.Contains("Fc 500 Hz Gain -2.0 dB"), "Drop trims the boxy 500 Hz");
    Check(Mix.Config(new MixPlan(Preset.Drop, Route.Stereo, 0, 80, "x")).Contains("Fc 3400 Hz Gain 0.0 dB"), "the 3.4 kHz lift follows the hit slider");
    Check(Mix.Config(new MixPlan(Preset.Well, Route.Stereo, 100, 100, "x")).Contains("Fc 3400 Hz Gain 2.0 dB"), "Well raises the shoe grit a little less");
}

// ---- Broadband footstep lift. Hit scales it. A repeated step retriggers. A steady tone and a gun do not. ----
{
    const int rate = 48000;
    float E(float[] x, int from, int count)
    {
        double t = 0;
        for (var i = from; i < from + count; i++) t += (double)x[i] * x[i];
        return (float)t;
    }
    void Put(float[] dst, int at, int len, float amp)
    {
        for (var i = 0; i < len; i++)
        {
            var env = MathF.Sin(i / (float)len * MathF.PI);
            var t = (at + i) / (float)rate;
            dst[at + i] = env * amp * (
                MathF.Sin(2f * MathF.PI * 180f * t)
                + MathF.Sin(2f * MathF.PI * 700f * t) * 0.75f
                + MathF.Sin(2f * MathF.PI * 3400f * t) * 0.35f);
        }
    }
    var len = (int)(rate * 0.032f);
    var at = (int)(rate * 0.10f);
    var at2 = at + (int)(rate * 0.200f);
    float[] Run(int hit, float amp, int bursts)
    {
        var left = new float[rate];
        Put(left, at, len, amp);
        if (bursts > 1) Put(left, at2, len, amp);
        TuneEngine.CompressLinked([left, new float[rate]], rate, hit);
        return left;
    }
    var off = Run(0, 0.02f, 2);
    var half = Run(50, 0.02f, 2);
    var full = Run(100, 0.02f, 2);
    var firstOff = E(off, at, len);
    var firstHalf = E(half, at, len);
    var firstFull = E(full, at, len);
    var secondOff = E(off, at2, len);
    var secondFull = E(full, at2, len);
    Check(firstFull > firstOff * 1.8f, $"a broadband step must get louder at full hit, {firstFull / firstOff:0.00}x");
    Check(firstHalf > firstOff * 1.15f && firstHalf < firstFull * 0.95f, $"half hit must sit between off and full, {firstHalf / firstOff:0.00}x");
    Check(secondFull > secondOff * 1.8f, $"a step 200 ms later must still be lifted, {secondFull / secondOff:0.00}x");

    var bodyQuiet = Run(100, 0.005f, 1);
    var bodyQuietOff = new float[rate];
    Put(bodyQuietOff, at, len, 0.005f);
    var bodyQuietDry = (float[])bodyQuietOff.Clone();
    TuneEngine.CompressLinked([bodyQuietOff, new float[rate]], rate, 0);
    Check(E(bodyQuiet, at, len) > E(bodyQuietOff, at, len) * 1.5f, "a quieter step must still be lifted");
    Check(E(bodyQuiet, at, len) > E(bodyQuietDry, at, len), "a quieter step must not be turned down");

    var close = Run(100, 0.45f, 1);
    var closePeak = close.Max(v => MathF.Abs(v));
    Check(closePeak < 0.98f && close.All(float.IsFinite), $"a close step must stay under the ceiling, peak {closePeak}");

    var bodySteady = new float[rate];
    for (var i = 0; i < rate; i++) bodySteady[i] = MathF.Sin(2f * MathF.PI * 700f * i / rate) * 0.03f;
    var bodySteadyOff = (float[])bodySteady.Clone();
    TuneEngine.CompressLinked([bodySteady, new float[rate]], rate, 100);
    TuneEngine.CompressLinked([bodySteadyOff, new float[rate]], rate, 0);
    var bodySteadyGain = E(bodySteady, rate - rate / 5, rate / 5) / E(bodySteadyOff, rate - rate / 5, rate / 5);
    Check(bodySteadyGain > 0.9f && bodySteadyGain < 1.1f, $"a steady tone must not get the extra lift, {bodySteadyGain}");

    var gun = new float[rate];
    for (var i = 0; i < rate; i++) gun[i] = MathF.Sin(2f * MathF.PI * 1400f * i / rate) * 0.9f;
    var gunOff = (float[])gun.Clone();
    TuneEngine.CompressLinked([gun, new float[rate]], rate, 100);
    TuneEngine.CompressLinked([gunOff, new float[rate]], rate, 0);
    var gunGain = E(gun, rate / 2, rate / 5) / E(gunOff, rate / 2, rate / 5);
    Check(gunGain > 0.9f && gunGain < 1.1f, $"a loud gun must not get the extra lift, {gunGain}");

    var under = new float[rate];
    var gunEar = new float[rate];
    Put(under, at, len, 0.02f);
    for (var i = 0; i < rate; i++) gunEar[i] = MathF.Sin(2f * MathF.PI * 1400f * i / rate) * 0.9f;
    var underDry = (float[])under.Clone();
    TuneEngine.CompressLinked([underDry, (float[])gunEar.Clone()], rate, 0);
    TuneEngine.CompressLinked([under, gunEar], rate, 100);
    var overlap = E(under, at, len) / MathF.Max(1e-12f, E(underDry, at, len));
    Check(overlap < (firstFull / firstOff) * 0.6f, $"a step under a gun must not get the full lift, {overlap:0.00} vs {firstFull / firstOff:0.00}");

    var boom = new float[rate];
    var seed = 17u;
    for (var i = 0; i < len; i++)
    {
        seed = seed * 1664525u + 1013904223u;
        var noise = ((seed >> 8) & 0xFFFFFF) / 16777216f * 2f - 1f;
        boom[at + i] = noise * 0.7f * MathF.Sin(i / (float)len * MathF.PI);
    }
    var boomOff = (float[])boom.Clone();
    TuneEngine.CompressLinked([boom, new float[rate]], rate, 100);
    TuneEngine.CompressLinked([boomOff, new float[rate]], rate, 0);
    var boomGain = E(boom, at, len) / MathF.Max(1e-12f, E(boomOff, at, len));
    Check(boomGain < 1.8f, $"a loud explosion-like burst must not be lifted like a step, {boomGain:0.00}x");
    Check(boom.All(float.IsFinite) && boom.Max(v => MathF.Abs(v)) < 0.98f, "an explosion-like burst must stay finite and under the ceiling");

    var left = new float[rate];
    var right = new float[rate];
    Put(left, at, len, 0.02f);
    for (var i = 0; i < len; i++) right[at + i] = left[at + i] * MathF.Pow(10f, -12f / 20f);
    var gapIn = 10f * MathF.Log10(E(left, at, len) / E(right, at, len));
    TuneEngine.CompressLinked([left, right], rate, 100);
    var gapOut = 10f * MathF.Log10(E(left, at, len) / E(right, at, len));
    Check(MathF.Abs(gapOut - gapIn) < 0.5f, $"the extra lift must keep the {gapIn:0.00} dB gap, got {gapOut:0.00}");

    var bodyAlone = new float[rate];
    var bodySilent = new float[rate];
    Put(bodyAlone, at, len, 0.02f);
    TuneEngine.CompressLinked([bodyAlone, bodySilent], rate, 100);
    Check(E(bodySilent, 0, rate) < 1e-10f, "a step in the left ear must not appear in the right");

    var many = new float[6][];
    for (var k = 0; k < 6; k++) many[k] = new float[rate];
    Put(many[0], at, len, 0.02f);
    TuneEngine.CompressLinked(many, rate, 100);
    Check(E(many[0], at, len) > firstOff, "six channels must still lift the step");
    for (var k = 1; k < 6; k++)
        Check(E(many[k], 0, rate) < 1e-10f, $"channel {k} was silent and must stay silent");

    var poison = new float[64];
    poison[8] = float.NaN;
    poison[9] = float.PositiveInfinity;
    TuneEngine.CompressLinked([poison], rate, 100);
    Check(poison.All(float.IsFinite), "a bad sample must not spread NaN or infinity");

    var otherRate = new float[44100];
    var otherOff = new float[44100];
    var otherLen = (int)(44100 * 0.032f);
    var otherAt = (int)(44100 * 0.10f);
    for (var i = 0; i < otherLen; i++)
    {
        var env = MathF.Sin(i / (float)otherLen * MathF.PI);
        var t = (otherAt + i) / 44100f;
        var s = env * 0.02f * (MathF.Sin(2f * MathF.PI * 180f * t) + MathF.Sin(2f * MathF.PI * 700f * t) * 0.75f);
        otherRate[otherAt + i] = s;
        otherOff[otherAt + i] = s;
    }
    TuneEngine.CompressLinked([otherRate, new float[44100]], 44100, 100);
    TuneEngine.CompressLinked([otherOff, new float[44100]], 44100, 0);
    Check(E(otherRate, otherAt, otherLen) > E(otherOff, otherAt, otherLen) * 1.4f, "the lift must follow a 44.1 kHz device");

    var bed = new float[rate * 3];
    var bedSeed = 99u;
    for (var i = 0; i < bed.Length; i++)
    {
        bedSeed = bedSeed * 1664525u + 1013904223u;
        bed[i] = (((bedSeed >> 8) & 0xFFFFFF) / 16777216f * 2f - 1f) * 0.01f;
    }
    var bedDry = (float[])bed.Clone();
    TuneEngine.CompressLinked([bed], rate, 100);
    var tail = E(bed, bed.Length - rate / 2, rate / 2) / E(bedDry, bed.Length - rate / 2, rate / 2);
    Check(bed.All(float.IsFinite) && tail < 1.5f, $"three seconds of bed noise must not keep rising, tail {tail:0.00}x");
}

// ---- Nova Pro: extra profile. Drop and Well stay. A hit is lifted. A steady tone is not. ----
{
    const int rate = 48000;
    double Db(float[] x, int from, int to)
    {
        double s = 0;
        for (var i = from; i < to; i++) s += (double)x[i] * x[i];
        return 10 * Math.Log10(s / (to - from) + 1e-20);
    }
    var nova = new MixPlan(Preset.Nova, Route.Stereo, 100, 40, endpoint);
    var novaText = Mix.Config(nova);
    Check(novaText.Contains("Fc 226 Hz Gain 7.5 dB"), "Nova puts the step body at 226 Hz");
    Check(novaText.Contains("Fc 700 Hz Gain 5.5 dB"), "Nova puts the step scrape at 700 Hz");
    Check(novaText.Contains("Fc 1700 Hz Gain 3.5 dB"), "Nova lifts the band that shows which side");
    Check(novaText.Contains("Fc 3300 Hz Gain 2.4 dB"), "Nova keeps the grit of a step without turning it into a shot");
    Check(novaText.Contains("Fc 78 Hz Gain 2.5 dB"), "Nova keeps the low thump of a step");
    Check(novaText.Contains("Fc 8000 Hz Gain -4.5 dB"), "Nova pulls the 8 kHz peak down");
    Check(!novaText.Contains("Fc 7200 Hz"), "Nova does not use the Drop peak");
    Check(!novaText.Contains("SL SR"), "stereo Nova must not depend on surround speakers");
    Check(Mix.Config(drop).Contains("Fc 7200 Hz") && !Mix.Config(drop).Contains("Fc 8000 Hz"), "Drop keeps its own curve");
    Check(Mix.PreampDb(nova) < -1f, "Nova preamp must hold the hottest band down");
    var novaPlugin = Mix.Config(nova, @"C:\Games\JesusKpekpesTune.dll");
    Check(novaPlugin.Contains("Nova 1 Hit 1.00"), "the plugin must be told this is Nova at full hit");
    Check(!Mix.Config(well, @"C:\Games\JesusKpekpesTune.dll").Contains("Nova "), "Well must not switch the plugin into Nova");
    var novaOff = Mix.Config(new MixPlan(Preset.Nova, Route.Stereo, 0, 0, endpoint));
    Check(novaOff.Contains("Fc 8000 Hz Gain -4.5 dB"), "the 8 kHz cut stays when the hit slider is down");
    Check(novaOff.Contains("Fc 226 Hz Gain 0.0 dB"), "the step boost follows the hit slider");
    Check(novaOff.Contains("Fc 78 Hz Gain 2.5 dB"), "the low thump stays when the hit slider is down");

    var tick = new float[rate];
    var tickR = new float[rate];
    for (var i = 0; i < rate; i++) tick[i] = MathF.Sin(2 * MathF.PI * 700 * i / rate) * 0.03f;
    var tickDry = (float[])tick.Clone();
    TuneEngine.ShapeNova([tick, tickR], rate, 100);
    var tickGain = Energy(tick, rate - rate / 5, rate / 5) / Energy(tickDry, rate - rate / 5, rate / 5);
    Check(tickGain > 0.7f && tickGain < 1.4f, $"a steady tick must not be lifted, gain {tickGain}");

    var burstAt = rate / 3;
    var burstLen = (int)(rate * 0.032f);
    var burst = new float[rate];
    var burstR = new float[rate];
    for (var i = 0; i < burstLen; i++)
    {
        var env = MathF.Sin(i / (float)burstLen * MathF.PI);
        burst[burstAt + i] = MathF.Sin(2 * MathF.PI * 700 * (burstAt + i) / rate) * 0.03f * env;
    }
    var burstDry = (float[])burst.Clone();
    TuneEngine.ShapeNova([burst, burstR], rate, 100);
    var burstGain = Energy(burst, burstAt, burstLen + 400) / Energy(burstDry, burstAt, burstLen + 400);
    Check(burstGain > tickGain * 2f, $"a step hit {burstGain} should beat the steady tone {tickGain}");

    float[] Gun(float amp)
    {
        var a = new float[rate];
        var at = rate / 5;
        var len = (int)(rate * 0.04f);
        for (var i = 0; i < len; i++)
        {
            var env = MathF.Sin(i / (float)len * MathF.PI);
            a[at + i] = MathF.Sin(2 * MathF.PI * 1400 * (at + i) / rate) * amp * env;
        }
        return a;
    }
    var ownL = Gun(0.55f);
    var ownR = Gun(0.55f);
    var enemyL = Gun(0.045f);
    var enemyR = new float[rate];
    var ownDryE = Energy(ownL, rate / 5, (int)(rate * 0.08f));
    var enemyDryE = Energy(enemyL, rate / 5, (int)(rate * 0.08f));
    TuneEngine.ShapeNova([ownL, ownR], rate, 100);
    TuneEngine.ShapeNova([enemyL, enemyR], rate, 100);
    var ownOut = Energy(ownL, rate / 5, (int)(rate * 0.08f));
    var enemyOut = Energy(enemyL, rate / 5, (int)(rate * 0.08f));
    Check(ownOut > ownDryE * 0.50f && ownOut < ownDryE * 1.80f, $"your own shot should stay loud, kept {ownOut / ownDryE}");
    Check(enemyOut > enemyDryE * 0.70f && enemyOut < enemyDryE * 5.0f, $"an enemy shot should stay audible and not take over, kept {enemyOut / enemyDryE}");

    var footAt = rate / 5;
    var footLen = (int)(rate * 0.04f);
    var footL = new float[rate];
    var footR = new float[rate];
    for (var i = 0; i < footLen; i++)
    {
        var env = MathF.Sin(i / (float)footLen * MathF.PI);
        var s = MathF.Sin(2 * MathF.PI * 220 * (footAt + i) / rate) * 0.12f * env;
        footL[footAt + i] = s;
        footR[footAt + i] = s;
    }
    var footDry = Energy(footL, footAt, (int)(rate * 0.08f));
    TuneEngine.ShapeNova([footL, footR], rate, 100);
    var footOut = Energy(footL, footAt, (int)(rate * 0.08f));
    Check(footOut > footDry * 3f, $"a centred footstep should come up like a cinema step, kept {footOut / footDry}");

    var sideL = Gun(0.40f);
    var sideR = new float[rate];
    var sideDry = Energy(sideL, rate / 5, (int)(rate * 0.08f));
    TuneEngine.ShapeNova([sideL, sideR], rate, 100);
    var sideOut = Energy(sideL, rate / 5, (int)(rate * 0.08f));
    Check(sideOut > sideDry * 0.9f, $"a shot in one ear is an enemy and must stay up, kept {sideOut / sideDry}");

    var quietHit = new float[200];
    TuneEngine.ShapeNova([quietHit, new float[200]], rate, 100);
    Check(quietHit.All(v => v == 0f), "Nova silence must stay silence");

    // Cinema sits after the tune. Safe is untouched. Quiet rises, a hot tone and hiss do not, a shot is not lifted.
    {
        float[] Sine(int n, float hz, float sineAmp)
        {
            var a = new float[n];
            for (var i = 0; i < n; i++) a[i] = MathF.Sin(2f * MathF.PI * hz * i / rate) * sineAmp;
            return a;
        }
        double RmsDb(float[] x, int from, int to)
        {
            double s = 0;
            for (var i = from; i < to; i++) s += (double)x[i] * x[i];
            return 10 * Math.Log10(s / (to - from) + 1e-20);
        }
        var cineN = rate * 2;
        var quietAmp = MathF.Pow(10f, -45f / 20f) * MathF.Sqrt(2f);
        var cineL = Sine(cineN, 1000f, quietAmp);
        var cineR = Sine(cineN, 1000f, quietAmp * MathF.Pow(10f, -10f / 20f));
        var cineDryL = (float[])cineL.Clone();
        var cineDryR = (float[])cineR.Clone();
        TuneEngine.ApplyLoud([cineL, cineR], rate, 0.67f);
        var cineUp = RmsDb(cineL, cineN / 2, cineN) - RmsDb(cineDryL, cineN / 2, cineN);
        var cineGapIn = RmsDb(cineDryL, cineN / 2, cineN) - RmsDb(cineDryR, cineN / 2, cineN);
        var cineGapOut = RmsDb(cineL, cineN / 2, cineN) - RmsDb(cineR, cineN / 2, cineN);
        Check(cineUp > 8.0, $"a quiet tone should come up, got {cineUp:0.0} dB");
        Check(Math.Abs(cineGapOut - cineGapIn) < 0.2, $"cinema must keep the ear gap, drift {cineGapOut - cineGapIn:0.00}");
        var hotAmp = MathF.Pow(10f, -6f / 20f) * MathF.Sqrt(2f);
        var hot = Sine(rate, 1000f, hotAmp);
        var hotDry = (float[])hot.Clone();
        TuneEngine.ApplyLoud([hot], rate, 1f);
        var hotDown = RmsDb(hot, rate / 2, rate) - RmsDb(hotDry, rate / 2, rate);
        Check(hotDown < -4.0, $"a hot tone must not be lifted, change {hotDown:0.0} dB");
        var hissAmp = MathF.Pow(10f, -70f / 20f) * MathF.Sqrt(2f);
        var hiss = Sine(rate, 4000f, hissAmp);
        var hissDry = (float[])hiss.Clone();
        TuneEngine.ApplyLoud([hiss], rate, 1f);
        var hissUp = RmsDb(hiss, rate / 2, rate) - RmsDb(hissDry, rate / 2, rate);
        Check(Math.Abs(hissUp) < 1.0, $"hiss must stay put, change {hissUp:0.00} dB");
        var untouched = Sine(1024, 180f, 0.02f);
        var untouchedCopy = (float[])untouched.Clone();
        TuneEngine.ApplyLoud([untouchedCopy], rate, 0f);
        Check(untouched.Zip(untouchedCopy).All(p => p.First == p.Second), "cinema off must not change a sample");
        var shotBed = Sine(rate * 2, 180f, MathF.Pow(10f, -36f / 20f));
        var shotAt = (int)(rate * 1.5f);
        var shotLen = (int)(rate * 0.01f);
        for (var i = 0; i < shotLen; i++)
            shotBed[shotAt + i] = MathF.Sin(2f * MathF.PI * 1400f * (shotAt + i) / rate) * 0.7f;
        var shotDry = (float[])shotBed.Clone();
        TuneEngine.ApplyLoud([shotBed], rate, 1f);
        var shotPeak = 0f;
        foreach (var sample in shotBed)
        {
            var a = MathF.Abs(sample);
            if (a > shotPeak) shotPeak = a;
        }
        var bedUp = RmsDb(shotBed, rate, (int)(rate * 1.3f)) - RmsDb(shotDry, rate, (int)(rate * 1.3f));
        var shotLift = RmsDb(shotBed, shotAt, shotAt + shotLen) - RmsDb(shotDry, shotAt, shotAt + shotLen);
        Check(shotPeak <= 0.95f, $"a shot must stay under the ceiling, peak {shotPeak:0.00}");
        Check(bedUp > 3.0, $"the quiet bed before the shot should still come up, {bedUp:0.0} dB");
        Check(shotLift < 1.0, $"a shot must not be lifted, {shotLift:0.00} dB");
    }

    var gapL = new float[rate];
    var gapR = new float[rate];
    var gapInL = new float[rate];
    var gapInR = new float[rate];
    var loudEar = 0.04f;
    var quietEar = loudEar * MathF.Pow(10f, -15f / 20f);
    for (var i = 0; i < rate; i++)
    {
        var wave = MathF.Sin(2 * MathF.PI * 3200 * i / rate);
        gapInL[i] = gapL[i] = wave * loudEar;
        gapInR[i] = gapR[i] = wave * quietEar;
    }
    Mix.Process(nova, gapL, gapR);
    var gapIn = Db(gapInL, rate / 2, rate) - Db(gapInR, rate / 2, rate);
    var gapOut = Db(gapL, rate / 2, rate) - Db(gapR, rate / 2, rate);
    Check(Math.Abs(gapOut - gapIn) < 1.0, $"Nova must keep the {gapIn:0.00} dB gap between the ears, got {gapOut:0.00}");

    var air = new float[rate];
    var airR = new float[rate];
    for (var i = 0; i < rate; i++) air[i] = MathF.Sin(2 * MathF.PI * 8000 * i / rate) * 0.2f;
    var airDry = (float[])air.Clone();
    Mix.Process(nova, air, airR);
    var airGain = Energy(air, rate - 4000, 4000) / Energy(airDry, rate - 4000, 4000);
    Check(airGain < 0.75f, $"the 8 kHz peak must come down, gain {airGain}");

    var rumble = new float[rate];
    var rumbleR = new float[rate];
    for (var i = 0; i < rate; i++) rumble[i] = MathF.Sin(2 * MathF.PI * 30 * i / rate) * 0.2f;
    var rumbleDry = (float[])rumble.Clone();
    Mix.Process(nova, rumble, rumbleR);
    Check(Energy(rumble, rate - 4000, 4000) < Energy(rumbleDry, rate - 4000, 4000), "mud under the step must be turned down");

    var body = new float[rate];
    var bodyR = new float[rate];
    for (var i = 0; i < rate; i++) body[i] = MathF.Sin(2 * MathF.PI * 226 * i / rate) * 0.05f;
    var bodyDry = (float[])body.Clone();
    Mix.Process(nova, body, bodyR);
    Check(Energy(body, rate - 4000, 4000) > Energy(bodyDry, rate - 4000, 4000) * 2f, "the step body must come up");

    var fold = new MixPlan(Preset.Nova, Route.Surround, 100, 40, endpoint);
    var foldText = Mix.Config(fold);
    Check(foldText.Contains("Copy: L=L+0.707*C+0.500*SL+0.320*RL R=R+0.707*C+0.500*SR+0.320*RR"), "Nova 7.1 fold keeps left on the left");
    Check(foldText.Contains("Preamp: -24.0 dB"), "Nova leaves the low speaker out");
    Check(!foldText.Contains("untested"), "Nova 7.1 is not the untested fold");
    var foldPlugin = Mix.Config(fold, @"C:\Games\JesusKpekpesTune.dll");
    Check(foldPlugin.Contains("Channel: L R C SL SR RL RR\r\nVSTPlugin:"), "Nova 7.1 must not let the low speaker lift a step");
    Check(Mix.Config(surroundPlan).Contains("Copy: L=L+0.5*C+0.25*SL+0.14*RL R=R+0.5*C+0.25*SR+0.14*RR"), "Drop 7.1 fold is unchanged");

    float[][] Ears() => [new float[rate], new float[rate], new float[rate], new float[rate], new float[rate], new float[rate]];
    void Hit(float[] ear)
    {
        for (var i = 0; i < burstLen; i++)
        {
            var env = MathF.Sin(i / (float)burstLen * MathF.PI);
            ear[burstAt + i] = MathF.Sin(2 * MathF.PI * 3200 * (burstAt + i) / rate) * 0.05f * env;
        }
    }
    var sideEars = Ears();
    Hit(sideEars[2]);
    Mix.Process(fold, sideEars[0], sideEars[1], sideEars[2], sideEars[3], sideEars[4], sideEars[5]);
    var sideLeftEnergy = Energy(sideEars[0], burstAt, burstLen + 800);
    var sideRightEnergy = Energy(sideEars[1], burstAt, burstLen + 800);
    Check(sideRightEnergy < sideLeftEnergy * 0.05f, $"a left side step leaked to the right, {sideRightEnergy} vs {sideLeftEnergy}");

    var rearEars = Ears();
    Hit(rearEars[5]);
    Mix.Process(fold, rearEars[0], rearEars[1], rearEars[2], rearEars[3], rearEars[4], rearEars[5]);
    var rearLeftEnergy = Energy(rearEars[0], burstAt, burstLen + 800);
    Check(sideLeftEnergy > rearLeftEnergy * 1.5f, $"a side step should beat a rear step, {sideLeftEnergy} vs {rearLeftEnergy}");
    Check(rearLeftEnergy > sideLeftEnergy * 0.05f, "a rear step must still be heard");
    Check(Energy(rearEars[1], burstAt, burstLen + 800) < rearLeftEnergy * 0.05f, "a left rear step leaked to the right");

    var centreEars = Ears();
    Hit(centreEars[4]);
    Mix.Process(fold, centreEars[0], centreEars[1], centreEars[2], centreEars[3], centreEars[4], centreEars[5]);
    var centreL = Energy(centreEars[0], burstAt, burstLen + 800);
    var centreR = Energy(centreEars[1], burstAt, burstLen + 800);
    var centreRatio = centreL / MathF.Max(1e-12f, centreR);
    Check(centreRatio > 0.9f && centreRatio < 1.1f, $"a centre step must stay in the middle, ratio {centreRatio}");
    Check(centreL > 1e-6f, "a centre step must be heard");
}

Check(Installer.SameHash("AB" + new string('0', 62), "ab" + new string('0', 62)), "hash compare must ignore case");
Check(!Installer.SameHash("AB" + new string('0', 62), "ac" + new string('0', 62)), "a different hash must not match");
Check(!Installer.SameHash("", ""), "an empty pin must never match");
Check(Installer.ApoFileFromRelease("{\"platform_releases\":{\"windows\":{\"filename\":\"/Equalizer APO/1.4/setup.exe\"}}}") == "/Equalizer APO/1.4/setup.exe", "release file name");
Check(Installer.ApoFileFromRelease("{\"platform_releases\":{}}") is null, "missing windows entry must give null");
Check(Installer.ApoFileFromRelease("not json") is null, "bad json must give null");
Check(Installer.CanInstall("ReaPlugs") && !Installer.CanInstall("HeSuVi"), "only APO and ReaPlugs download");

// ---- Boost step: off writes exactly what was written before, on adds two plugin settings ----
{
    var plain = Mix.Config(new MixPlan(Preset.Drop, Route.Stereo, 100, 80, "x"), "C:\\p\\t.dll");
    var boosted = Mix.Config(new MixPlan(Preset.Drop, Route.Stereo, 100, 80, "x", Level.Safe, true, 75), "C:\\p\\t.dll");
    Check(plain.Contains("VSTPlugin: Library \"C:\\p\\t.dll\" Hit 1.00"), "Drop writes Footstep hit into the plugin");
    Check(!plain.Contains("Boost"), "Boost step off must not change the config");
    Check(boosted.Contains("Hit 1.00 Boost 1 Power 0.75"), "Boost step on adds Boost and Power after the hit setting");
    Check(boosted.Replace(" Boost 1 Power 0.75", "") == plain, "Boost step changes nothing else in the config");
    Check(Mix.Config(new MixPlan(Preset.Drop, Route.Stereo, 0, 80, "x"), "C:\\p\\t.dll").Contains("Hit 0.00"), "Hit 0 is written, so the extra lift is off");
    Check(Mix.Config(new MixPlan(Preset.Well, Route.Stereo, 80, 100, "x"), "C:\\p\\t.dll").Contains("Hit 0.80") && !Mix.Config(new MixPlan(Preset.Well, Route.Stereo, 80, 100, "x"), "C:\\p\\t.dll").Contains("Nova "), "Well gets the hit setting and stays out of Nova");
}

// ---- PC report: plain words, real line breaks ----
{
    var raw = "== PC optimizer - state ==\n  [FAIL] Fast startup off  - found 1\n  [FAIL] TcpNoDelay (global)  - not set\n  [WARN] Monitor refresh  - running 60 Hz\n  [PASS] Secure Boot  - on\n  SCORE: 15%  (17 of 113 checks passed, 2 warnings, 6 not applicable)";
    var items = PcReport.Items(raw);
    Check(items.Count == 4, "four result lines expected, got " + items.Count);
    Check(items[0].Name == "Fast startup off" && items[0].Detail == "found 1", "name and detail must split on the dash");
    Check(PcReport.Group("Nagle off: TCPNoDelay (Wi-Fi 2)") == "Internet delay", "network settings group");
    Check(PcReport.Group("Microsoft.XboxGamingOverlay") == "Xbox apps that run in the background", "xbox before game");
    var plain = PcReport.Verify(raw);
    Check(plain.Contains("15% ready"), "the score must be said plainly");
    Check(plain.Contains("Nothing was changed"), "the check must say it only looked");
    Check(plain.Contains("Monitor refresh"), "a warning must be listed for the person to do");
    Check(!plain.Replace("\r\n", "").Contains('\n'), "line breaks must be CRLF for the text box");
    Check(PcReport.Optimized("Done. Restart Windows once.", 0).StartsWith("Finished."), "a clean run says finished");
    Check(PcReport.Optimized("boom", 1).StartsWith("It stopped"), "a failed run says it stopped");
}
Check(NetCheck.Verdict(540, 510, false).Contains("too high"), "a 540 ms line must be called too high");
Check(NetCheck.Verdict(20, 25, true).Contains("very good"), "a 20 ms line is very good");
Check(NetCheck.Verdict(-1, -1, false).Contains("No answer"), "no ping at all must be said");

// Damaged Call of Duty options files. The parser may only change a real "Key@index = value" line.
{
    CodPlan Feed(string text) => CodProfile.Plan(text, CodProfile.Chosen(false, 200));
    var junk = new[]
    {
        "",
        "\n\n",
        "// only a comment\n",
        "this is not an options file",
        "NvidiaReflex = Enabled\n",
        "NvidiaReflex@ = Enabled\n",
        "@0;1 = Enabled\n",
        "NvidiaReflex@0 = Enabled\n",
        " =  = \n",
        new string('A', 20000) + "\n",
        "NvidiaReflex@0;1;2 = Enabled\0boost\n",
        "// NvidiaReflex@0;1;2 = false\nCapFps@0;1;2 = false\n",
    };
    foreach (var sample in junk)
    {
        try
        {
            var plan = Feed(sample);
            var body = plan.NewText;
            Check(body != null, "a damaged options file must still return text");
            Check(body != null && !body.Contains("MaxFpsInGame@0"), "a missing cap line must not be invented");
        }
        catch (Exception ex)
        {
            Check(false, "damaged options file threw " + ex.GetType().Name);
        }
    }
    var mixed = "// keep me\nNvidiaReflex@0;33761;11445 = Enabled // note\nNOT A LINE\nCapFps@0;1;2 = false\n";
    var mixedPlan = Feed(mixed);
    Check(mixedPlan.NewText.StartsWith("// keep me\n"), "a comment above a real line stays");
    Check(mixedPlan.NewText.Contains("NOT A LINE\n"), "a damaged line between real lines stays");
    Check(mixedPlan.NewText.Contains("= Enabled + boost // note"), "a real reflex line still updates beside damage");
    Check(mixedPlan.NewText.Contains("CapFps@0;1;2 = true"), "a real cap line still updates beside damage");
    var twice = "NvidiaReflex@0;1;2 = Enabled\nNvidiaReflex@0;9;9 = Enabled\n";
    var twicePlan = Feed(twice);
    Check(twicePlan.NewText.StartsWith("NvidiaReflex@0;1;2 = Enabled + boost\n"), "the first copy of a key is the one that changes");
    Check(twicePlan.NewText.EndsWith("NvidiaReflex@0;9;9 = Enabled\n"), "a second copy of the same key is left alone");
    var random = new Random(7);
    for (var n = 0; n < 200; n++)
    {
        var len = random.Next(0, 300);
        var chars = new char[len];
        for (var i = 0; i < len; i++) chars[i] = (char)random.Next(32, 64);
        var planted = n % 5 == 0;
        var noise = new string(chars);
        if (planted) noise += "\nNvidiaReflex@0;4;4 = Enabled // x\n";
        try
        {
            var plan = Feed(noise);
            if (planted)
                Check(plan.NewText.Contains("= Enabled + boost // x"), "a real line inside random text still updates");
            else
                Check(plan.Changes.Count == 0, "random text with no real line must not be rewritten");
        }
        catch (Exception ex)
        {
            Check(false, "random options text threw " + ex.GetType().Name);
            break;
        }
    }
}

// The C plugin and the C# preview are given the same samples. They have to come out the same.
{
    var root = FindTuneRoot();
    var pipe = Environment.GetEnvironmentVariable("TUNE_PIPE");
    string? bin = null;
    if (!string.IsNullOrWhiteSpace(pipe))
    {
        Check(File.Exists(pipe), "TUNE_PIPE was set but the C program is not there");
        bin = File.Exists(pipe) ? pipe : null;
    }
    else if (root != null)
    {
        bin = CompileTunePipe(root);
    }
    Check(bin != null, "the C sound code was not compiled, so it was not compared with C#");
    if (bin != null)
    {
        const int rate = 48000;
        float[] Tone(int n, float hz, float amp)
        {
            var a = new float[n];
            for (var i = 0; i < n; i++) a[i] = MathF.Sin(2f * MathF.PI * hz * i / rate) * amp;
            return a;
        }
        float[] Step(int n, float hz, float amp)
        {
            var a = new float[n];
            var at = n / 5;
            var len = (int)(rate * 0.032f);
            for (var i = 0; i < len && at + i < n; i++)
            {
                var env = MathF.Sin(i / (float)len * MathF.PI);
                a[at + i] = MathF.Sin(2f * MathF.PI * hz * (at + i) / rate) * amp * env;
            }
            return a;
        }
        float[] Noise(int n, float amp, uint seed)
        {
            var a = new float[n];
            var s = seed;
            for (var i = 0; i < n; i++)
            {
                s = s * 1664525u + 1013904223u;
                a[i] = (((s >> 8) & 0xFFFFFF) / 16777216f * 2f - 1f) * amp;
            }
            return a;
        }
        var worst = 0f;
        var worstName = "";
        void Same(string name, int mode, float hit, params float[][] ears) => Gap(name, mode, hit, 0f, ears);
        void Gap(string name, int mode, float hit, float loud, params float[][] ears)
        {
            var diff = TuneGap(bin, mode, hit, rate, loud, ears);
            if (worstName.Length == 0 || diff > worst) { worst = diff; worstName = name; }
            Check(diff >= 0f && diff < 0.0001f, $"{name}: C and C# differ by {diff}");
        }
        var quietRight = Tone(8192, 180f, 0.02f * MathF.Pow(10f, -15f / 20f));
        Same("classic quiet foot", 0, 1f, Tone(8192, 180f, 0.02f), quietRight);
        Same("classic loud gun", 0, 1f, Tone(4096, 1400f, 0.95f), Tone(4096, 1000f, 0.95f));
        Same("classic silence", 0, 1f, new float[256], new float[256]);
        Same("classic one ear", 0, 1f, Tone(2048, 180f, 0.03f));
        Same("classic noise", 0, 1f, Noise(4096, 0.08f, 3), Noise(4096, 0.08f, 9));
        Same("classic step tick", 0, 1f, Step(16384, 3400f, 0.01f), Step(16384, 3400f, 0.004f));
        Same("classic tick under gun", 0, 1f, Step(16384, 3400f, 0.01f), Tone(16384, 1400f, 0.9f));
        Same("nova step", 1, 1f, Step(16384, 3200f, 0.03f), Step(16384, 220f, 0.01f));
        Same("nova steady", 1, 1f, Tone(24000, 3200f, 0.03f), Tone(24000, 220f, 0.02f));
        Same("nova hit down", 1, 0f, Step(8192, 3200f, 0.03f), new float[8192]);
        Same("nova noise", 1, 0.6f, Noise(8192, 0.05f, 11), Noise(8192, 0.05f, 13));
        Gap("cinema quiet", 0, 1f, 0.67f, Tone(16384, 1000f, 0.005f), Tone(16384, 1000f, 0.002f));
        Gap("cinema hot", 0, 1f, 1f, Tone(8192, 1000f, 0.5f));
        Gap("cinema hiss", 0, 1f, 1f, Tone(4096, 4000f, 0.0003f));
        var shot = Tone(8192, 180f, 0.01f);
        for (var i = 6000; i < 6200 && i < shot.Length; i++) shot[i] = MathF.Sin(2f * MathF.PI * 1400f * i / rate) * 0.6f;
        Gap("cinema shot", 0, 1f, 1f, shot, (float[])shot.Clone());
        Gap("nova cinema", 1, 1f, 0.67f, Step(8192, 3200f, 0.03f), Tone(8192, 220f, 0.01f));
        var dryFoot = Tone(8192, 180f, 0.02f);
        var wetFoot = (float[])dryFoot.Clone();
        TuneEngine.CompressLinked([wetFoot, (float[])quietRight.Clone()], rate);
        Check(Energy(wetFoot, 6000, 2000) > Energy(dryFoot, 6000, 2000) * 1.5f, "the compared foot sample was not actually lifted");
        if (worst < 0.0001f) Console.WriteLine($"C and C# match. Largest sample gap {worst:0.00000000} on {worstName}.");
    }
}

static string? FindTuneRoot()
{
    foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
    {
        var dir = new DirectoryInfo(start);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "plugin", "tune.c"))) return dir.FullName;
            dir = dir.Parent;
        }
    }
    return null;
}

static string? CompileTunePipe(string root)
{
    string? gcc = null;
    foreach (var name in new[] { "gcc", "cc" })
    {
        try
        {
            using var probe = Process.Start(new ProcessStartInfo(name, "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            if (probe == null) continue;
            probe.WaitForExit(8000);
            if (probe.ExitCode == 0) { gcc = name; break; }
        }
        catch { }
    }
    if (gcc == null) return null;
    var bin = Path.Combine(Path.GetTempPath(), "kpekpes-tunepipe");
    using var built = new Process();
    built.StartInfo.FileName = gcc;
    built.StartInfo.UseShellExecute = false;
    built.StartInfo.RedirectStandardError = true;
    built.StartInfo.ArgumentList.Add("-DTUNE_CHECK");
    built.StartInfo.ArgumentList.Add("-O2");
    built.StartInfo.ArgumentList.Add("-o");
    built.StartInfo.ArgumentList.Add(bin);
    built.StartInfo.ArgumentList.Add(Path.Combine(root, "plugin", "tune.c"));
    built.StartInfo.ArgumentList.Add("-lm");
    built.Start();
    var err = built.StandardError.ReadToEnd();
    built.WaitForExit();
    if (built.ExitCode != 0)
    {
        Check(false, "the C sound code did not compile: " + err.Trim());
        return null;
    }
    return bin;
}

static float TuneGap(string bin, int mode, float hit, int rate, float loud, float[][] ears)
{
    var frames = ears.Min(e => e.Length);
    var ms = new MemoryStream();
    using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
    {
        w.Write(System.Text.Encoding.ASCII.GetBytes("TNP1"));
        w.Write(ears.Length);
        w.Write(frames);
        w.Write(mode);
        w.Write(rate);
        w.Write(hit);
        w.Write(loud);
        foreach (var ear in ears)
            for (var i = 0; i < frames; i++) w.Write(ear[i]);
    }
    using var proc = new Process();
    proc.StartInfo.FileName = bin;
    proc.StartInfo.UseShellExecute = false;
    proc.StartInfo.RedirectStandardInput = true;
    proc.StartInfo.RedirectStandardOutput = true;
    proc.StartInfo.RedirectStandardError = true;
    proc.StartInfo.ArgumentList.Add("pipe");
    proc.Start();
    proc.StandardInput.BaseStream.Write(ms.ToArray());
    proc.StandardInput.Close();
    var need = ears.Length * frames * sizeof(float);
    var raw = new byte[need];
    var got = 0;
    while (got < need)
    {
        var n = proc.StandardOutput.BaseStream.Read(raw, got, need - got);
        if (n == 0) break;
        got += n;
    }
    var err = proc.StandardError.ReadToEnd();
    proc.WaitForExit();
    if (proc.ExitCode != 0 || got != need)
    {
        Check(false, "the C sound code did not return samples" + (err.Length == 0 ? "" : ": " + err.Trim()));
        return -1f;
    }
    var copy = ears.Select(e =>
    {
        var a = new float[frames];
        Array.Copy(e, a, frames);
        return a;
    }).ToArray();
    if (mode == 0) TuneEngine.CompressLinked(copy, rate, (int)MathF.Round(hit * 100f));
    else TuneEngine.ShapeNova(copy, rate, (int)MathF.Round(hit * 100f));
    if (loud >= 0.001f) TuneEngine.ApplyLoud(copy, rate, loud);
    var worst = 0f;
    for (var c = 0; c < ears.Length; c++)
    {
        for (var i = 0; i < frames; i++)
        {
            var sample = BitConverter.ToSingle(raw, (c * frames + i) * sizeof(float));
            var gap = MathF.Abs(sample - copy[c][i]);
            if (float.IsNaN(gap)) return 1f;
            if (gap > worst) worst = gap;
        }
    }
    return worst;
}

// ---- updater: which release, which files, and a swap that can always be undone ----
{
    const string host = "https://github.com/keremu-coder/JesusKpekpes/releases/download/";
    static string Rel(string tag, bool draft = false, bool pre = false, bool assets = true, string from = host)
    {
        var list = assets
            ? "{\"name\":\"" + Updater.ZipName + "\",\"browser_download_url\":\"" + from + tag + "/" + Updater.ZipName + "\"},"
              + "{\"name\":\"" + Updater.SumsName + "\",\"browser_download_url\":\"" + from + tag + "/" + Updater.SumsName + "\"}"
            : "";
        return "{\"tag_name\":\"" + tag + "\",\"draft\":" + (draft ? "true" : "false") + ",\"prerelease\":" + (pre ? "true" : "false") + ",\"assets\":[" + list + "]}";
    }
    static string All(params string[] releases) => "[" + string.Join(",", releases) + "]";
    var now = new Version(1, 0, 9);

    Check(Updater.ParseVersion("v1.0.10") == new Version(1, 0, 10), "v1.0.10 should be version 1.0.10");
    Check(Updater.ParseVersion("1.0.9") == new Version(1, 0, 9), "1.0.9 should be a version");
    Check(Updater.ParseVersion("v1.0") is null && Updater.ParseVersion("build-ae5aec7") is null
        && Updater.ParseVersion("v1.0.9-beta") is null && Updater.ParseVersion("") is null && Updater.ParseVersion(null) is null,
        "only plain x.y.z is a release version");
    Check(Updater.Normalize(new Version(1, 0, 9, 0)) == new Version(1, 0, 9) && Updater.Current() >= new Version(0, 0, 0), "a version with a fourth number should equal the plain one");
    Check(!Updater.CanUpdate(new Version(0, 0, 0)) && Updater.CanUpdate(new Version(1, 0, 0)), "a hand-made 0.0.0 build must not update itself");

    var pick = Updater.Pick(All(Rel("v1.0.10"), Rel("v1.0.9")), now);
    Check(pick is not null && pick.Version == new Version(1, 0, 10) && pick.ZipUrl.EndsWith("/v1.0.10/" + Updater.ZipName), "the newer release should be picked");
    Check(Updater.Pick(All(Rel("v1.0.9"), Rel("v1.0.10")), new Version(1, 0, 8))?.Version == new Version(1, 0, 10), "1.0.10 is newer than 1.0.9, not older");
    Check(Updater.Pick(All(Rel("v1.0.11", assets: false), Rel("v1.0.10")), now)?.Version == new Version(1, 0, 10), "a release without files (a failed build) should be passed over");
    Check(Updater.Pick(All(Rel("v1.0.12", draft: true), Rel("v1.0.11", pre: true), Rel("build-abc123"), Rel("v1.0.9")), now) is null, "drafts, pre-releases and builds are not updates");
    Check(Updater.Pick(All(Rel("v1.0.9")), now) is null && Updater.Pick(All(Rel("v1.0.8")), now) is null, "the same or an older release is not an update");
    Check(Updater.Pick(All(Rel("v1.0.10", from: "https://example.com/")), now) is null, "files from another site must be refused");
    Check(Updater.Pick("not json", now) is null && Updater.Pick("{}", now) is null && Updater.Pick("[]", now) is null, "bad answers mean no update");

    var v4 = System.Net.IPAddress.Parse("1.2.3.4");
    var v6 = System.Net.IPAddress.Parse("2001:db8::1");
    var ordered = Updater.InternetFirst([v6, v4]);
    Check(ordered[0].Equals(v4) && ordered[1].Equals(v6), "the update check tries IPv4 before a broken IPv6 route");
    var feed = "<entry><link href=\"https://github.com/keremu-coder/JesusKpekpes/releases/tag/v1.0.34\"/></entry>"
        + "<entry><link href=\"https://github.com/keremu-coder/JesusKpekpes/releases/tag/v1.0.33\"/></entry>"
        + "<entry><link href=\"https://github.com/keremu-coder/JesusKpekpes/releases/tag/build-93e778f\"/></entry>";
    var fromFeed = Updater.FromFeed(feed, new Version(1, 0, 33));
    Check(fromFeed is not null && fromFeed.Version == new Version(1, 0, 34) && fromFeed.ZipUrl.EndsWith("/v1.0.34/" + Updater.ZipName) && fromFeed.SumsUrl.Contains(Updater.SumsName),
        "when the API is blocked, the public releases page still names the newer version");
    Check(Updater.FromFeed(feed, new Version(1, 0, 34)) is null && Updater.FromFeed("", new Version(1, 0, 0)) is null, "the feed does not offer the running version or an empty page");

    var line = new string('a', 64);
    var sums = line + "  " + Updater.ZipName + "\r\n" + new string('b', 64) + " *other.zip\r\n";
    Check(Updater.HashFor(sums, Updater.ZipName) == line.ToUpperInvariant() && Updater.HashFor(sums, "other.zip") == new string('B', 64), "the checksum should be read for each file");
    Check(Updater.HashFor("short  " + Updater.ZipName, Updater.ZipName) is null && Updater.HashFor(sums, "missing.zip") is null, "a bad or missing checksum must give null");

    var root = Path.Combine(Path.GetTempPath(), "kpk-up-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    static bool Throws(Action act)
    {
        try { act(); return false; }
        catch (InvalidDataException) { return true; }
    }
    Check(Throws(() => Updater.SafeDest(root, "../evil.txt")) && Throws(() => Updater.SafeDest(root, "..\\evil.txt"))
        && Throws(() => Updater.SafeDest(root, "a/../../evil.txt")) && !Throws(() => Updater.SafeDest(root, "pc/Kpekpes.ps1")) && !Throws(() => Updater.SafeDest(root, "pc\\lib\\Core.ps1")),
        "an entry must never land outside the folder");

    var good = Path.Combine(root, "good.zip");
    using (var z = System.IO.Compression.ZipFile.Open(good, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var w = new StreamWriter(z.CreateEntry("JesusKpekpes.exe").Open())) w.Write("new exe");
        using (var w = new StreamWriter(z.CreateEntry("pc/Kpekpes.ps1").Open())) w.Write("new script");
    }
    var unpacked = Path.Combine(root, "unpacked");
    Updater.Unpack(good, unpacked);
    Check(File.ReadAllText(Path.Combine(unpacked, "JesusKpekpes.exe")) == "new exe" && File.ReadAllText(Path.Combine(unpacked, "pc", "Kpekpes.ps1")) == "new script", "the zip should unpack with its folders");
    var evil = Path.Combine(root, "evil.zip");
    using (var z = System.IO.Compression.ZipFile.Open(evil, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var w = new StreamWriter(z.CreateEntry("fine.txt").Open())) w.Write("x");
        using (var w = new StreamWriter(z.CreateEntry("../outside.txt").Open())) w.Write("x");
    }
    var evilTo = Path.Combine(root, "evil-out");
    Check(Throws(() => Updater.Unpack(evil, evilTo)) && !File.Exists(Path.Combine(root, "outside.txt")) && !Directory.Exists(evilTo), "a zip with an unsafe path must be refused before anything is written");

    static void Put(string folder, string name, string text)
    {
        var path = Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
    static string Get(string folder, string name) => File.ReadAllText(Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar)));
    static string Snapshot(string folder) => string.Join("|", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .OrderBy(f => f, StringComparer.Ordinal).Select(f => Path.GetRelativePath(folder, f) + "=" + File.ReadAllText(f)));

    var app = Path.Combine(root, "app");
    var stage = Path.Combine(root, "stage");
    Put(app, "JesusKpekpes.exe", "old exe");
    Put(app, "same.dll", "same");
    Put(app, "sub/b.txt", "old b");
    Put(app, "keep.txt", "the person's own file");
    Put(stage, "JesusKpekpes.exe", "new exe");
    Put(stage, "same.dll", "same");
    Put(stage, "sub/b.txt", "new b");
    Put(stage, "sub/deeper/c.txt", "new c");

    var before = Snapshot(app);
    var broken = Updater.Apply(stage, app, rel => rel.EndsWith("c.txt", StringComparison.Ordinal));
    Check(broken.Length > 0 && Snapshot(app) == before, "a failed update must leave the program folder exactly as it was");
    var brokenFirst = Updater.Apply(stage, app, rel => rel == "JesusKpekpes.exe");
    Check(brokenFirst.Length > 0 && Snapshot(app) == before, "a failure on the first file must also leave it as it was");

    var worked = Updater.Apply(stage, app);
    Check(worked.Length == 0, "the update should apply: " + worked);
    Check(Get(app, "JesusKpekpes.exe") == "new exe" && Get(app, "sub/b.txt") == "new b" && Get(app, "sub/deeper/c.txt") == "new c", "the new files should be in place");
    Check(Get(app, "same.dll") == "same" && Get(app, "keep.txt") == "the person's own file", "files that are the same or not in the update stay as they are");
    Check(Get(app, "JesusKpekpes.exe" + Updater.OldSuffix) == "old exe" && Get(app, "sub/b.txt" + Updater.OldSuffix) == "old b" && !File.Exists(Path.Combine(app, "same.dll" + Updater.OldSuffix)),
        "each replaced file should be kept as .kpekpes-old until the swap is finished");

    Directory.CreateDirectory(Path.Combine(app, Updater.WorkFolder, "new"));
    Updater.Tidy(app);
    Check(!Directory.EnumerateFiles(app, "*" + Updater.OldSuffix, SearchOption.AllDirectories).Any() && !Directory.Exists(Path.Combine(app, Updater.WorkFolder)) && Get(app, "JesusKpekpes.exe") == "new exe",
        "tidying removes the kept old files and the work folder and nothing else");

    Check(Updater.Describe("ok|1.0.10").StartsWith("Updated to version 1.0.10.", StringComparison.Ordinal) && Updater.Describe("failed|disk full.").Contains("still on the old version"), "the result sentences should be plain");
    try { Directory.Delete(root, true); } catch (IOException) { }
}

var blocked = new Win32Exception(4551, "An Application Control policy has blocked this file.");
Check(LaunchNote.Blocked(blocked) && LaunchNote.AfterInstall(blocked).StartsWith("Installed.", StringComparison.Ordinal) && !LaunchNote.AfterInstall(blocked).Contains("Install stopped", StringComparison.Ordinal),
    "a policy block means the copy is in place and Windows refused to start it");
Check(LaunchNote.AfterInstall(new InvalidOperationException("disk full")).Contains("did not open", StringComparison.Ordinal), "a different launch error stays a different sentence");

foreach (var rate in new[] { 44100, 48000, 96000, 192000 })
{
    var length = rate / 2;
    var burstLen = (int)(rate * 0.032);
    var burstAt = rate / 10;
    var burst = new float[length];
    var burstR = new float[length];
    for (var i = 0; i < burstLen; i++)
    {
        var env = MathF.Sin(i / (float)burstLen * MathF.PI);
        burst[burstAt + i] = MathF.Sin(2 * MathF.PI * 700 * (burstAt + i) / rate) * 0.03f * env;
    }
    var burstDry = (float[])burst.Clone();
    TuneEngine.ShapeNova([burst, burstR], rate, 100);
    var burstGain = Energy(burst, burstAt, burstLen + rate / 100) / Energy(burstDry, burstAt, burstLen + rate / 100);
    Check(float.IsFinite(burstGain) && burstGain > 1.5f, $"a 32 ms step at {rate} Hz must be lifted by a detector timed to that rate, gain {burstGain}");

    var steadyTone = new float[length];
    var steadyToneR = new float[length];
    for (var i = 0; i < length; i++) steadyTone[i] = MathF.Sin(2 * MathF.PI * 700 * i / rate) * 0.03f;
    var steadyDry = (float[])steadyTone.Clone();
    TuneEngine.ShapeNova([steadyTone, steadyToneR], rate, 100);
    var toneGain = Energy(steadyTone, length - length / 5, length / 5) / Energy(steadyDry, length - length / 5, length / 5);
    Check(float.IsFinite(toneGain) && toneGain > 0.7f && toneGain < 1.4f, $"a steady tone at {rate} Hz must not be lifted, gain {toneGain}");

    var bodyLen = Math.Max(rate / 5, 256);
    var body = new float[bodyLen];
    var bodyR = new float[bodyLen];
    for (var i = 0; i < bodyLen; i++) body[i] = MathF.Sin(2 * MathF.PI * 226 * i / rate) * 0.05f;
    var bodyDry = (float[])body.Clone();
    Mix.Process(new MixPlan(Preset.Nova, Route.Stereo, 100, 40, ""), body, bodyR, sampleRate: rate);
    var from = bodyLen / 2;
    var count = Math.Max(bodyLen / 5, 1);
    Check(body.All(float.IsFinite) && Energy(body, from, count) > Energy(bodyDry, from, count),
        $"the 226 Hz step filter must use {rate} Hz, not a fixed rate");
}

Console.WriteLine("engine ok");

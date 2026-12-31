// (not in pbrt-v4) magiview3/RenderTab.cs
//
// RenderTab: one render of the viewer. The render runs in a process of its own (RenderWorker, started with this program's own file and
// "--render"), and the tab holds what the viewer has of it: the shared files that the process writes its images in and reads the
// viewer's asks from (SharedRender), the process, the light layers of the scene, the last image. A process that fails, or that ends
// without saying so, ends only its tab: the last image stays, and the words of what happened are in the console.
//
//     RenderTab tab = new RenderTab(sceneFile);  tab.Start(haltSpp, haltTime, interval);
//     (every tenth of a second)  if (tab.Poll()) { show tab.LatestImage }
//     tab.Pause(), Resume(), Stop(), SetThreads(n), LayersChanged();  tab.Close() ends the process

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using pbrt;

namespace magiview3
{
    // RenderTab Definition
    public sealed class RenderTab : IDisposable
    {
        // RenderTab Public Methods
        public RenderTab(string sceneFile)
        {
            this.sceneFile = sceneFile;
            Layers = new LightLayers();
        }

        // The files of renders that a viewer that was killed left behind (those of a day ago and more) are deleted
        public static void CleanOldRuns()
        {
            try
            {
                if (!Directory.Exists(RunsDirectory))
                {
                    return;
                }
                foreach (string file in Directory.GetFiles(RunsDirectory))
                {
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(1))
                    {
                        File.Delete(file);
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        public string SceneFile
        {
            get { return sceneFile; }
        }

        // The name of the scene, for the tab
        public string Title
        {
            get { return Path.GetFileNameWithoutExtension(sceneFile); }
        }

        // The light layers of this scene (the names and lights come from the process; the settings are the viewer's)
        public LightLayers Layers { get; private set; }

        // The exposure, temperature and colours of the combined image of this render, as the Light Groups panel has them (null: not set yet)
        public double[] ViewSettings { get; set; }

        public pbrt.Image LatestImage { get; private set; }

        // The image that the Denoise panel made of this render (null: none yet); it stays while the render goes on
        public DenoisedImage Denoised { get; set; }
        // A denoise has just finished: the Denoised layer is the one shown the next time the image of the tab is shown
        public bool ShowDenoisedNext { get; set; }

        // The layers that the Pipeline panel made of this render (null: none yet); they stay while the render goes on
        public System.Collections.Generic.List<PipelineLayer> PipelineLayers { get; set; }

        // (not in pbrt-v4) The importance mask that is painted for this scene, and the picture of it over the film: made at the first stroke,
        // when the size of the image is known; the render reads the mask from the shared file when the integrator is "mlt" with progressivenoise
        public MaskPainter Mask { get; private set; }

        public System.Windows.Media.Imaging.WriteableBitmap MaskOverlay { get; set; }

        // Whether the render uses the noise aware importance (the process says so when its integrator starts: "mlt" with progressivenoise); the
        // selection and mask tools, the Brush and the Noise Aware windows are for such a render only
        // Whether the settings of the Noise Aware window have been sent to the render that this tab runs now (a tab that renders again starts with none sent)
        public bool NoiseSettingsSent;

        public bool NoiseAware
        {
            get { return shared != null && shared.NoiseAware; }
        }

        public bool EnsureMask(double blend)
        {
            if (Mask != null)
            {
                return true;
            }
            if (shared == null || LatestImage == null || !shared.OpenMask())
            {
                return false;
            }
            pbrt.Point2i resolution = LatestImage.Resolution();
            Mask = new MaskPainter(resolution.x, resolution.y);
            shared.MaskBlend = blend;
            return true;
        }

        public void WriteMask(byte[] block, int x, int y, int width, int height)
        {
            if (shared != null)
            {
                shared.WriteMask(block, x, y, width, height);
            }
        }

        // Whether the outlier paths of the render mark their pixels on the firefly map
        public void SetPathOutliers(bool on)
        {
            if (shared != null)
            {
                shared.SetPathOutliers(on);
            }
        }

        // The noise aware settings go to the render, which takes them at the end of its next epoch
        public void SetNoiseSettings(double fireflyBoost, int fireflyGrow, double pilotShare, double noiseShare, double tailShare)
        {
            if (shared != null)
            {
                shared.SetNoiseSettings(fireflyBoost, fireflyGrow, pilotShare, noiseShare, tailShare);
            }
        }

        // How much of the luminance the render is asked to follow besides the weights (0 to 1; below 0: it was not asked); the render takes it at the
        // end of its next epoch
        public void SetLuminanceScale(double scale)
        {
            requestedScale = scale;
            if (shared != null)
            {
                shared.SetLuminanceScale(scale);
            }
        }

        // What the render follows: what it was asked to, or what its scene says (below 0 until the render has said)
        public double LuminanceScale
        {
            get { return requestedScale >= 0 ? requestedScale : (shared != null ? shared.LuminanceScaleOfRender : -1); }
        }

        private double requestedScale = -1;

        public void SetMaskBlend(double blend)
        {
            if (shared != null)
            {
                shared.MaskBlend = blend;
                // (the render reads the mask again when the number goes up: the blend is read with it)
                if (Mask != null && Mask.IsPainted)
                {
                    shared.WriteMask(new byte[0], 0, 0, 0, 0);
                }
            }
        }

        // The halt conditions, the seconds between the updates and the threads wanted of this scene (the text of the toolbar boxes
        // while this tab is the shown one)
        public string HaltSppText { get; set; } = "0";

        public string HaltTimeText { get; set; } = "0";

        public string UpdateText { get; set; } = "0.5";

        // The limits as they were last entered (Enter, or leaving the box): a number half typed does not stop the render
        public double HaltSppLimit { get; set; }

        public double HaltTimeLimit { get; set; }

        // 0: the process chooses
        public int ThreadsWantedCount { get; private set; }

        // Whether the layers have been told by the process (and are in Layers)
        public bool HasLayers
        {
            get { return layersRead; }
        }

        // Starts the render, in a new process (the one that ran before, if there was one, is ended)
        public void Start(int haltSpp, double haltTime, double developInterval)
        {
            Close();
            Directory.CreateDirectory(RunsDirectory);
            headerFile = Path.Combine(RunsDirectory, Guid.NewGuid().ToString("N") + ".hdr");
            shared = SharedRender.Create(headerFile);
            activeTicks = 0;
            lastTick = 0;
            lastState = RenderState.Starting;
            NoiseSettingsSent = false;
            shared.HaltSpp = haltSpp;
            shared.HaltTime = haltTime;
            shared.DevelopInterval = developInterval;
            shared.ViewerProcess = Environment.ProcessId;
            if (ThreadsWantedCount > 0)
            {
                shared.ThreadsWanted = ThreadsWantedCount;
            }
            Layers = new LightLayers();
            LatestImage = null;
            layersRead = false;
            knownGeneration = 0;
            failed = false;
            stopping = false;
            reported = false;
            failure = null;
            string program = Environment.ProcessPath;
            ProcessStartInfo info = new ProcessStartInfo(program);
            // (a program that runs under the dotnet host is started by its own file)
            if (string.Equals(Path.GetFileNameWithoutExtension(program), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                info.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly().Location);
            }
            info.ArgumentList.Add("--render");
            info.ArgumentList.Add(sceneFile);
            info.ArgumentList.Add(headerFile);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            info.StandardErrorEncoding = Encoding.UTF8;
            process = new Process();
            process.StartInfo = info;
            process.OutputDataReceived += OnWorkerOutput;
            process.ErrorDataReceived += OnWorkerOutput;
            process.Start();
            JobObject.Add(process);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            ConsoleWindow.Message("[" + Title + "] render process " + process.Id + " started");
        }

        // Takes what the process has written since the last call: true if there is a new image
        public bool Poll()
        {
            if (shared == null)
            {
                return false;
            }
            if (!layersRead && shared.ReadLayers(Layers))
            {
                layersRead = true;
            }
            bool changed = false;
            pbrt.Image image = shared.ReadImage(ref knownGeneration);
            if (image != null)
            {
                LatestImage = image;
                changed = true;
            }
            RenderState workerState = shared.State;
            // The seconds of rendering: counted here, from the state the render was in during each interval between two polls, so that
            // the time of a pause is never in them
            long now = Stopwatch.GetTimestamp();
            if (lastTick != 0 && (lastState == RenderState.Starting || lastState == RenderState.Rendering))
            {
                activeTicks += now - lastTick;
            }
            lastTick = now;
            lastState = workerState;
            bool active = workerState == RenderState.Starting || workerState == RenderState.Rendering || workerState == RenderState.Paused;
            if (active && process != null && process.HasExited && !failed)
            {
                // (it ended and did not say that it had: a fault that no one in the process could catch)
                failed = true;
                failure = "The render process ended without a message (exit code " + process.ExitCode + "). The last image is kept.";
            }
            else if (workerState == RenderState.Failed && !failed)
            {
                failed = true;
                failure = shared.Message;
            }
            if (failed && !reported)
            {
                reported = true;
                ConsoleWindow.Message("[" + Title + "] " + failure);
                ConsoleWindow.Show();
            }
            return changed;
        }

        public RenderState State
        {
            get
            {
                if (shared == null)
                {
                    return RenderState.Finished;
                }
                return failed ? RenderState.Failed : shared.State;
            }
        }

        // The words of why the render failed
        public string Failure
        {
            get { return failure; }
        }

        // Whether a render is under way (starting, rendering or paused)
        public bool IsActive
        {
            get
            {
                RenderState state = State;
                return shared != null && (state == RenderState.Starting || state == RenderState.Rendering || state == RenderState.Paused);
            }
        }

        public bool IsPaused
        {
            get { return State == RenderState.Paused; }
        }

        // The stop has been asked for, and the render has not ended yet
        public bool IsStopping
        {
            get { return stopping && IsActive; }
        }

        // What the render is doing before its first pass (empty when it is doing nothing of the kind), and the share of it that is done
        public string Phase
        {
            get { return shared == null ? "" : shared.Phase; }
        }

        public double PhaseFraction
        {
            get { return shared == null ? 0 : shared.PhaseFraction; }
        }

        public int Passes
        {
            get { return shared == null ? 0 : shared.Passes; }
        }

        public double Elapsed
        {
            get { return shared == null ? 0 : (double)activeTicks / Stopwatch.Frequency; }
        }

        public double ImageSpp
        {
            get { return shared == null ? 0 : shared.ImageSpp; }
        }

        public int Threads
        {
            get { return shared == null ? 0 : shared.Threads; }
        }

        // The memory that the process uses, in megabytes
        public double ProcessMemory
        {
            get
            {
                try
                {
                    return process == null || process.HasExited ? 0 : process.WorkingSet64 / 1048576.0;
                }
                catch (Exception)
                {
                    return 0;
                }
            }
        }

        public void Pause()
        {
            if (shared != null)
            {
                shared.PauseRequested = true;
            }
        }

        public void Resume()
        {
            if (shared != null)
            {
                shared.PauseRequested = false;
            }
        }

        // The render ends with the pass it is in
        public void Stop()
        {
            if (shared != null)
            {
                stopping = true;
                shared.PauseRequested = false;
                shared.StopRequested = true;
            }
        }

        public void SetThreads(int count)
        {
            ThreadsWantedCount = Math.Max(1, count);
            if (shared != null)
            {
                shared.ThreadsWanted = Math.Max(1, count);
            }
        }

        // The settings of the layers have changed: the process makes the image again
        public void LayersChanged()
        {
            if (shared != null && layersRead)
            {
                shared.WriteLayerSettings(Layers);
            }
        }

        // The process is ended, and the files of the render are deleted. The last image stays.
        public void Close()
        {
            if (shared != null)
            {
                shared.Quit = true;
            }
            if (process != null)
            {
                try
                {
                    if (!process.WaitForExit(2000))
                    {
                        process.Kill(true);
                    }
                }
                catch (Exception)
                {
                }
                process.Dispose();
                process = null;
            }
            if (shared != null)
            {
                shared.Dispose();
                shared = null;
                SharedRender.Delete(headerFile);
            }
        }

        // The same, without the wait: the process is told to quit at once, and waiting for it to end (two seconds at most, then it is killed) and deleting the
        // files of the render are done on another thread, so the window is not held while a tab is closed
        public void CloseInBackground()
        {
            SharedRender closingShared = shared;
            Process closingProcess = process;
            string closingHeaderFile = headerFile;
            shared = null;
            process = null;
            if (closingShared != null)
            {
                closingShared.Quit = true;
            }
            Task.Run(delegate ()
            {
                if (closingProcess != null)
                {
                    try
                    {
                        if (!closingProcess.WaitForExit(2000))
                        {
                            closingProcess.Kill(true);
                        }
                    }
                    catch (Exception)
                    {
                    }
                    closingProcess.Dispose();
                }
                if (closingShared != null)
                {
                    closingShared.Dispose();
                    SharedRender.Delete(closingHeaderFile);
                }
            });
        }

        public void Dispose()
        {
            Close();
        }

        // RenderTab Private Methods
        private void OnWorkerOutput(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null)
            {
                return;
            }
            // (a progress bar redraws its line with carriage returns: the last draw is what is kept)
            string line = e.Data;
            int at = line.LastIndexOf('\r');
            if (at >= 0)
            {
                line = line.Substring(at + 1);
            }
            if (line.Trim().Length > 0)
            {
                ConsoleWindow.WriteLine("[" + Title + "] " + line);
            }
        }

        private static string RunsDirectory
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "magiview3", "runs");
            }
        }

        // RenderTab Private Members
        private readonly string sceneFile;
        private SharedRender shared;
        private long activeTicks;
        private long lastTick;
        private RenderState lastState;
        private Process process;
        private string headerFile;
        private int knownGeneration;
        private bool layersRead, failed, stopping, reported;
        private string failure;
    }
}

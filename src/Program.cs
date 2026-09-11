using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ScreenCaptureApp {


    /// <summary>
    /// キューに保存するフレームデータクラス
    /// </summary>
    public class FrameData {

        public Bitmap Image { get; set; }
        public string Path { get; set; }

        public FrameData(Bitmap image, string path) {

            this.Image = image;
            this.Path = path;
        }
    }

    /// <summary>
    /// マウスカーソル合成用 Win32 API クラス
    /// </summary>
    public static class CursorCapture {

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT {

            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CURSORINFO {

            public Int32 cbSize;
            public Int32 flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO {

            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        private const Int32 CURSOR_SHOWING = 0x00000001;

        [DllImport("user32.dll")]
        private static extern bool GetCursorInfo(out CURSORINFO pci);

        [DllImport("user32.dll")]
        private static extern bool DrawIcon(IntPtr hDC, int X, int Y, IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);


        /// <summary>
        /// Graphics オブジェクトに現在のマウスカーソルを描画します。
        /// </summary>
        /// <param name="g"></param>
        public static void DrawCursorToGraphics(Graphics g) {

            CURSORINFO cursorInfo = new CURSORINFO();
            cursorInfo.cbSize = Marshal.SizeOf(cursorInfo);

            if (GetCursorInfo(out cursorInfo) && cursorInfo.flags == CURSOR_SHOWING) {

                ICONINFO iconInfo;
                if (GetIconInfo(cursorInfo.hCursor, out iconInfo)) {

                    int x = cursorInfo.ptScreenPos.x - iconInfo.xHotspot;
                    int y = cursorInfo.ptScreenPos.y - iconInfo.yHotspot;

                    IntPtr hdc = g.GetHdc();
                    try {
                        DrawIcon(hdc, x, y, cursorInfo.hCursor);
                    }
                    finally {
                        g.ReleaseHdc(hdc);
                    }

                    if (iconInfo.hbmColor != IntPtr.Zero) DeleteObject(iconInfo.hbmColor);
                    if (iconInfo.hbmMask != IntPtr.Zero) DeleteObject(iconInfo.hbmMask);
                }
            }
        }
    }

    public class MainForm : Form {

        private Button btnStart;
        private Button btnStop;

        private Button btnOpen;

        private StatusBar statusBar;

        private bool isCapturing = false;
        private BlockingCollection<FrameData> imageQueue;
        private Task captureTask;
        private Task saveTask;

        private int targetFps = 10; // 10〜30 FPSの間で指定
        private readonly string outputFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Captures");


        /// <summary>
        /// MainForm のコンストラクタ
        /// </summary>
        public MainForm() {

            InitializeComponent();
        }


        /// <summary>
        /// フォームの初期化処理
        /// </summary>
        private void InitializeComponent() {

            // 
            // MainForm
            // 
            this.ClientSize = new Size(Settings.WIDTH, Settings.HEIGHT);
            this.Icon = Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.Name = "MainForm";
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Text = Settings.APP_NAME;
            this.Font = new Font(Settings.FONT_NAME, Settings.FONT_SIZE_9);
            this.BackColor = Settings.BACK_COLOR;

            this.ResumeLayout(false);
            this.PerformLayout();

            // 
            // btnStart
            // 
            this.btnStart = new Button();
            this.btnStart.Location = new Point(40, 30);
            this.btnStart.Name = "btnStart";
            this.btnStart.Size = new Size(90, 40);
            this.btnStart.Text = Settings.BUTTON_START;
            this.btnStart.UseVisualStyleBackColor = true;
            this.btnStart.Click += new EventHandler(this.btnStart_Click);
            this.btnStart.Font = new Font(Settings.FONT_NAME, Settings.FONT_SIZE_16);
            this.btnStart.ForeColor = Color.Red;
            this.Controls.Add(this.btnStart);

            // 
            // btnStop
            // 
            this.btnStop = new Button();
            this.btnStop.Enabled = false;
            this.btnStop.Location = new Point(170, 30);
            this.btnStop.Name = "btnStop";
            this.btnStop.Size = new Size(90, 40);
            this.btnStop.Text = Settings.BUTTON_STOP;
            this.btnStop.UseVisualStyleBackColor = true;
            this.btnStop.Click += new EventHandler(this.btnStop_Click);
            this.btnStop.Font = new Font(Settings.FONT_NAME, Settings.FONT_SIZE_16);
            this.btnStop.ForeColor = Color.LimeGreen;
            this.Controls.Add(this.btnStop);

            // 
            // btnOpen
            // 
            this.btnOpen = new Button();
            this.btnOpen.Enabled = true;
            this.btnOpen.Location = new Point(270, 80);
            this.btnOpen.Name = "btnStop";
            this.btnOpen.Size = new Size(30, 28);
            this.btnOpen.Text = Settings.BUTTON_OPEN;
            this.btnOpen.UseVisualStyleBackColor = true;
            this.btnOpen.Click += new EventHandler(this.btnOpen_Click);
            this.btnOpen.BackColor = Color.Khaki;
            this.btnOpen.ForeColor = Color.Black;
            this.Controls.Add(this.btnOpen);

            //
            // statusBar
            //
            this.statusBar = new StatusBar();
            this.statusBar.Text = Settings.STATUS_STOPPED;
            this.Controls.Add(statusBar);

            this.SuspendLayout();
        }


        /// <summary>
        /// 【開くボタン】キャプチャー画像を保存したフォルダーを開く
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void btnOpen_Click(object sender, EventArgs e) {

            if (!Directory.Exists(outputFolder))
                return;

            //動詞に"explore"を指定して開く
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = outputFolder;
            psi.Verb = "explore";
            Process.Start(psi);
        }

        /// <summary>
        /// 【開始ボタン】キャプチャーと保存処理を開始する
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void btnStart_Click(object sender, EventArgs e) {

            if (!Directory.Exists(outputFolder))
                Directory.CreateDirectory(outputFolder);

            // UI状態の更新
            btnStart.Enabled = false;
            btnStop.Enabled = true;
            btnOpen.Enabled = false;
            statusBar.Text = Settings.STATUS_NOW_CAPTURING;

            this.WindowState = FormWindowState.Minimized;

            Thread.Sleep(Settings.PAUSE_TIME);

            isCapturing = true;
            imageQueue = new BlockingCollection<FrameData>();

            // 1. 保存タスク起動
            saveTask = Task.Run(() => SaveWorker());

            // 2. キャプチャータスク起動
            captureTask = Task.Run(() => CaptureWorker(targetFps, outputFolder));
        }


        /// <summary>
        /// 【停止ボタン】キャプチャーと保存処理を終了する
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void btnStop_Click(object sender, EventArgs e) {

            btnStop.Enabled = false;
            statusBar.Text = Settings.STATUS_NOW_SAVING;

            // キャプチャーループの停止設定
            isCapturing = false;
            if (captureTask != null)
                await captureTask;

            // キューの追加終了を通知し、残りの画像ファイル保存の完了を待機
            if (imageQueue != null) {

                imageQueue.CompleteAdding();
                if (saveTask != null)
                    await saveTask;
            }

            statusBar.Text = Settings.STATUS_ALL_SAVED;
            btnStart.Enabled = true;
            btnOpen.Enabled = true;
        }


        /// <summary>
        /// 【生産者】画面キャプチャを行い、キューに追加する
        /// </summary>
        /// <param name="fps"></param>
        /// <param name="outputFolder"></param>
        private void CaptureWorker(int fps, string outputFolder) {

            double intervalMs = 1000.0 / fps;

            int width = Screen.PrimaryScreen.Bounds.Width;
            int height = Screen.PrimaryScreen.Bounds.Height;

            int frameCount = 0;

            Stopwatch sw = new Stopwatch();

            while (isCapturing) {

                sw.Restart();

                Bitmap bitmap = new Bitmap(width, height);
                using (Graphics g = Graphics.FromImage(bitmap)) {

                    // 1. 画面コピー
                    g.CopyFromScreen(0, 0, 0, 0, bitmap.Size, CopyPixelOperation.SourceCopy);

                    // 2. カーソル描画
                    CursorCapture.DrawCursorToGraphics(g);
                }

                string filePath = Path.Combine(outputFolder, string.Format("frame_{0:D6}.jpg", frameCount));
                imageQueue.Add(new FrameData(bitmap, filePath));

                frameCount++;

                sw.Stop();
                int elapsedMs = (int)sw.ElapsedMilliseconds;
                int sleepTime = (int)intervalMs - elapsedMs;

                if (sleepTime > 0)
                    Thread.Sleep(sleepTime);
            }
        }


        /// <summary>
        /// 【消費者】キューから順次読み出してディスクに書き込む
        /// </summary>
        private void SaveWorker() {

            EncoderParameters encoderParams = new EncoderParameters(1);
            encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, 80L);
            ImageCodecInfo jpegEncoder = GetEncoder(ImageFormat.Jpeg);

            foreach (FrameData item in imageQueue.GetConsumingEnumerable()) {

                using (Bitmap bmp = item.Image) {
                    if (jpegEncoder != null)
                        bmp.Save(item.Path, jpegEncoder, encoderParams);
                    else
                        bmp.Save(item.Path, ImageFormat.Jpeg);
                }
            }
        }


        /// <summary>
        /// 指定された画像形式のエンコーダを取得する
        /// </summary>
        /// <param name="format"></param>
        /// <returns></returns>
        private ImageCodecInfo GetEncoder(ImageFormat format) {

            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            
            foreach (ImageCodecInfo codec in codecs) {
                if (codec.FormatID == format.Guid)
                    return codec;
            }

            return null;
        }


        [STAThread]
        public static void Main() {

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    public static class Settings {

        public static readonly string APP_NAME      = "Screen Recorder";

        public static readonly int WIDTH            = 300;
        public static readonly int HEIGHT           = 130;

        public static readonly string FONT_NAME     = "Meiryo UI";

        public static readonly int FONT_SIZE_9      = 9;
        public static readonly int FONT_SIZE_16     = 16;

        public static int FPS                       = 10;

        public static int PAUSE_TIME                = 2000;

        public static readonly Color BACK_COLOR     = Color.FromArgb(0xa0, 0xa0, 0xa0);
        public static readonly Color FORE_COLOR     = Color.FromArgb(0xff, 0xff, 0x00);

        public static readonly string BUTTON_START          = "⏺";
        public static readonly string BUTTON_STOP           = "⏸";
        public static readonly string BUTTON_OPEN           = "📂";

        public static readonly string STATUS_STOPPED        = "😎 ステータス: 停止中";
        public static readonly string STATUS_NOW_CAPTURING  = "😃 ステータス: キャプチャー中...";
        public static readonly string STATUS_NOW_SAVING     = "🫠 ステータス: 保存処理中...";
        public static readonly string STATUS_ALL_SAVED      = "😗 ステータス: 保存完了";
    }
}
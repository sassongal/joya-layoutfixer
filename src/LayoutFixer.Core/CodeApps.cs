namespace LayoutFixer.Core;

/// Terminals and code editors, where auto-fix runs in careful mode (see <see cref="TypingContext.Careful"/>).
public static class CodeApps
{
    public static readonly string[] Default =
    [
        "WindowsTerminal.exe", "OpenConsole.exe", "cmd.exe", "powershell.exe", "pwsh.exe", "conhost.exe",
        "mintty.exe", "putty.exe", "kitty.exe", "alacritty.exe", "wezterm-gui.exe", "warp.exe",
        "Code.exe", "Cursor.exe", "Windsurf.exe", "devenv.exe", "rider64.exe", "idea64.exe", "pycharm64.exe", "webstorm64.exe",
        "Orca.exe", "Vibeyard.exe",
    ];

    /// The same on a Mac, by bundle id.
    public static readonly string[] Mac =
    [
        "com.apple.Terminal", "com.googlecode.iterm2", "com.mitchellh.ghostty", "net.kovidgoyal.kitty", "org.alacritty",
        "com.github.wez.wezterm", "dev.warp.Warp-Stable", "com.apple.dt.Xcode", "com.microsoft.VSCode", "com.todesktop.230313mzl4w4u92",
        "com.exafunction.windsurf", "dev.zed.Zed", "com.sublimetext.4", "com.jetbrains.intellij", "com.jetbrains.pycharm",
        "com.jetbrains.WebStorm", "com.jetbrains.rider",
    ];

    /// Commands and keywords. Typed correctly they are never touched; typed on the Hebrew layout they are fixed at once.
    private static readonly HashSet<string> Terms = new((
        "ls cd cp mv rm ps vi vim nano pwd cat top df du ln su git npm npx pnpm yarn bun node deno pip pipx uv uvx py python python3 " +
        "sudo ssh scp grep rg sed awk curl wget chmod chown mkdir rmdir touch echo find kill tail head less more sort uniq xargs tar zip unzip " +
        "docker kubectl helm terraform make cmake gcc clang cargo rustc go dotnet java javac mvn gradle php composer ruby gem " +
        "claude codex cursor code gemini ollama hermes gh aws gcloud az vercel supabase wrangler ffmpeg " +
        "dir cls del copy move ren type set exit clear history which where man help env export source alias " +
        "init clone add commit push pull fetch merge rebase checkout branch status diff log stash reset tag remote " +
        "install uninstall update upgrade run build start stop restart test dev serve deploy lint exec login logout " +
        "def class return import from async await const let var function func fn int str bool char void null none true false " +
        "if else elif for while do try catch except finally with switch case break continue new this self public private static " +
        "select insert update delete where join order by group limit table create drop alter " +
        "src lib bin tmp usr etc var opt dist app api css html json yaml argv argc xhr pwsh uuid jwt jti nbf rhs lhs vcpu cwd ajv kbd yml toml env tsx jsx ts js cs md txt sh bat exe sql xml " +
        // short names that turn up in code and spell something in Hebrew. Not pgo or cnv: פעם and במה are far more common
        "nbrs kwds newurl newrow newcc drv pypy netrc btn pkt hsv hsl canv tcsh nvtx cfg cxx ctxt npz fnptr fptr ptrs avg btc nvm nvcc pkl fpu nntp " +
        "tgz tbz ebx xbm pbm fsck rwx bzr cnf gdk authreq vba auxv bsr tmpv fputs").Split(' '),
        StringComparer.OrdinalIgnoreCase);

    public static bool IsTerm(string core) => Terms.Contains(core);
}

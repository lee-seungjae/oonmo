namespace Oonmo;

// 브라우저 주소창처럼 현재 파일 경로를 선택해 복사하거나, 고쳐서 다른 파일을 연다.
internal sealed partial class MainWindow
{
    private bool pathEditing;
    private bool pathSubmitting;
    private string pathText = "";
    private MainWindowViewModel.PathOpenError? pathError;

    private static bool IsPathShortcut(KeyEvent e)
    {
        // macOS는 Safari 단축키인 Cmd+L만 쓴다. Alt+D는 글자 입력이다.
        if (OperatingSystem.IsMacOS())
            return e.PhysicalKey == PhysicalKey.KeyL && e.Modifiers == KeyModifiers.Meta;
        return e.PhysicalKey == PhysicalKey.KeyL && e.Modifiers == KeyModifiers.Control
            || e.PhysicalKey == PhysicalKey.KeyD && e.Modifiers == KeyModifiers.Alt;
    }

    // 주소창에 평소 표시할 경로. 오류 페이지에서는 시도한 경로가 주소로 남는다.
    private string CurrentPath => pathError is { Page: true } ? pathText : Model.FilePath ?? "";

    private void ShowPath()
    {
        CloseSlash();
        if (panel != null) Dismiss();
        BeginPathEdit();
        FocusAfterLayout("PathBox", true);
    }

    private void BeginPathEdit()
    {
        if (pathEditing) return;
        pathText = CurrentPath;
        if (pathError is { Page: false }) pathError = null;
        pathEditing = true;
        Refresh();
    }

    private void ClosePath()
    {
        pathEditing = false;
        // 오류 페이지는 주소를 고쳐 열거나 다른 파일을 열 때까지 남는다.
        if (pathError is not { Page: true }) pathError = null;
        pathText = CurrentPath;
        Refresh();
        // 오류 페이지에서 돌아올 때는 편집기가 아직 화면에 없어, 레이아웃 뒤에 포커스를 줘야 한다.
        Root!.RequestAfterLayout(() => Surface.Focus());
    }

    // 경로 칸이 열려 있는 동안에는 Esc와 Enter만 가로채고, 나머지는 입력 칸이 받는다.
    private bool PathKey(KeyEvent e)
    {
        if (!pathEditing) return false;
        if (e.PhysicalKey == PhysicalKey.Escape && e.Modifiers == KeyModifiers.None)
        {
            // 오류 페이지에서는 시도한 경로가 주소로 남아 있어야 하므로 칸을 닫지 않고 다시 선택한다.
            if (pathError is { Page: true }) FocusAfterLayout("PathBox", true);
            else ClosePath();
            return true;
        }
        if (e.PhysicalKey == PhysicalKey.Enter && e.Modifiers == KeyModifiers.None)
        {
            SubmitPath();
            return true;
        }
        // 나머지 단축키는 브라우저 주소창처럼 그대로 동작한다. 복사·붙여넣기 등은 입력 칸이 처리한다.
        return false;
    }

    private async void SubmitPath()
    {
        if (pathSubmitting || Model.Busy) return;
        pathSubmitting = true;
        try
        {
            var (done, error, path) = await Model.OpenPath(pathText);
            if (done) ClosePath();
            else
            {
                // 브라우저 주소창처럼 시도한 전체 경로를 칸에 남긴다.
                if (path != null) pathText = path;
                pathError = error;
                pathEditing = true;
                Refresh();
                FocusAfterLayout("PathBox", true);
            }
        }
        finally { pathSubmitting = false; }
    }

    private Div PathErrorPage()
    {
        var error = pathError!;
        return new Div
        {
            Id = "PathError", Class = "path-error-page",
            Children =
            {
                new Div
                {
                    Class = "path-error-card",
                    Children =
                    {
                        new Div { Class = "path-error-icon", Children = { "!" } },
                        Label("PathErrorTitle", error.Title, "path-error-title"),
                        Label("PathErrorDetail", error.Detail, "path-error-detail"),
                        Label("PathErrorPath", pathText, "path-error-path"),
                        Label("PathErrorHint", "위 경로 칸에서 고쳐 Enter를 누르세요.",
                            "path-error-hint")
                    }
                }
            }
        };
    }

    private Div PathField()
    {
        var input = Edit("PathBox", pathEditing ? pathText : CurrentPath, Model.FileName, value =>
        {
            pathEditing = true;
            pathText = value;
            // 오류 페이지는 다시 열기에 성공할 때까지 그대로 둔다.
            if (pathError is { Page: false }) { pathError = null; Refresh(); }
        });
        // 주소창을 클릭하면 Alt+D를 누른 것처럼 전체 경로가 선택된다.
        input.OnFocus = _ =>
        {
            if (pathEditing) return;
            BeginPathEdit();
            FocusAfterLayout("PathBox", true);
        };
        input.OnBlur = _ =>
        {
            // Enter로 열지 않고 떠나면 표시를 현재 경로로 되돌린다.
            if (!pathEditing || pathSubmitting) return;
            pathEditing = false;
            pathText = CurrentPath;
            Refresh();
        };
        input.Class = "path-box";
        var field = Box("row grow document-name", input);
        // 경로 칸 위에서는 창 드래그가 아니라 글자 선택이 돼야 한다.
        field.Attributes["data-window-region"] = "client";
        return field;
    }
}

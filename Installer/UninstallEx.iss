[Code]
var
  ShouldDeleteAppData: Boolean;

function IsAppProcessRunning(): Boolean;
var
  ResultCode, I: Integer;
  Output: TExecOutput;
  Prefix: String;
begin
  Result := False;
  // Use CSV output to avoid 25-character truncation and match exact image name
  Prefix := '"' + Lowercase('{#MyAppExeName}') + '",';
  if ExecAndCaptureOutput(ExpandConstant('{sys}\tasklist.exe'),
    '/NH /FO CSV /FI "IMAGENAME eq {#MyAppExeName}"', '',
    SW_HIDE, ewWaitUntilTerminated, ResultCode, Output) and (ResultCode = 0) then
  begin
    for I := 0 to GetArrayLength(Output.StdOut) - 1 do
    begin
      if Pos(Prefix, Lowercase(Trim(Output.StdOut[I]))) = 1 then
      begin
        Result := True;
        exit;
      end;
    end;
  end;
end;

procedure TerminateAppProcess();
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM "{#MyAppExeName}" /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

function PromptUninstallOptions(): Boolean;
var
  CustomForm: TSetupForm;
  ProcessRunning: Boolean;
  InfoLabel: TLabel;
  KeepDataCheck: TNewCheckBox;
  BtnUninstall, BtnCancel: TNewButton;
  BtnWidth: Integer;
begin
  Result := False;
  ShouldDeleteAppData := False;
  ProcessRunning := IsAppProcessRunning();

  // CreateCustomForm automatically scales client dimensions for DPI and applies modern dark/light theme
  CustomForm := CreateCustomForm(480, 215, False, True);
  try
    CustomForm.Caption := ExpandConstant('{cm:UninstallWizardTitle}');

    InfoLabel := TLabel.Create(CustomForm);
    InfoLabel.Parent := CustomForm;
    InfoLabel.Left := ScaleX(20);
    InfoLabel.Top := ScaleY(18);
    InfoLabel.AutoSize := False;
    InfoLabel.Width := CustomForm.ClientWidth - ScaleX(40);
    InfoLabel.Height := ScaleY(95);
    InfoLabel.WordWrap := True;
    if ProcessRunning then
      InfoLabel.Caption := ExpandConstant('{cm:UninstallProcessRunning}')
    else
      InfoLabel.Caption := ExpandConstant('{cm:UninstallPreparing}');

    KeepDataCheck := TNewCheckBox.Create(CustomForm);
    KeepDataCheck.Parent := CustomForm;
    KeepDataCheck.Left := ScaleX(20);
    KeepDataCheck.Top := InfoLabel.Top + InfoLabel.Height + ScaleY(12);
    KeepDataCheck.Width := CustomForm.ClientWidth - ScaleX(40);
    KeepDataCheck.Height := ScaleY(22);
    KeepDataCheck.Caption := ExpandConstant('{cm:KeepUserData}');
    KeepDataCheck.Checked := True;

    BtnUninstall := TNewButton.Create(CustomForm);
    BtnUninstall.Parent := CustomForm;
    BtnUninstall.Caption := ExpandConstant('{cm:ContinueUninstall}');
    BtnUninstall.ModalResult := mrOk;
    BtnUninstall.Default := True;
    BtnUninstall.Height := ScaleY(26);

    BtnCancel := TNewButton.Create(CustomForm);
    BtnCancel.Parent := CustomForm;
    BtnCancel.Caption := ExpandConstant('{cm:UninstallCancel}');
    BtnCancel.ModalResult := mrCancel;
    BtnCancel.Cancel := True;
    BtnCancel.Height := ScaleY(26);

    BtnWidth := CustomForm.CalculateButtonWidth([BtnUninstall.Caption, BtnCancel.Caption]);
    BtnUninstall.Width := BtnWidth;
    BtnCancel.Width := BtnWidth;

    BtnCancel.Top := CustomForm.ClientHeight - BtnCancel.Height - ScaleY(14);
    BtnUninstall.Top := BtnCancel.Top;
    BtnCancel.Left := CustomForm.ClientWidth - BtnCancel.Width - ScaleX(16);
    BtnUninstall.Left := BtnCancel.Left - BtnUninstall.Width - ScaleX(8);

    CustomForm.ActiveControl := BtnUninstall;

    if CustomForm.ShowModal() = mrOk then
    begin
      if ProcessRunning then
      begin
        TerminateAppProcess();
      end;
      ShouldDeleteAppData := not KeepDataCheck.Checked;
      Result := True;
    end;
  finally
    CustomForm.Free;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    if UninstallSilent then
    begin
      // Silent uninstall: keep user data by default and close running process without modal prompt
      ShouldDeleteAppData := False;
      if IsAppProcessRunning() then
      begin
        TerminateAppProcess();
      end;
    end
    else if not PromptUninstallOptions() then
    begin
      Abort;
    end;
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    if ShouldDeleteAppData then
    begin
      // Delete only YiffBrowser's own data folder, leaving parent RainbowWolfer directory intact
      DelTree(ExpandConstant('{#MyAppDataDir}'), True, True, True);
    end;
  end;
end;

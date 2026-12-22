Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"

!define APPNAME "Utilo"
!ifndef VERSION
  !define VERSION "1.0.0"
!endif
!ifndef OUTNAME
  !define OUTNAME "Utilo-Instalador-${VERSION}.exe"
!endif
!define PUBLISHER "Utilo"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Utilo"
!define PKGNAME "Utilo.MenuDeContexto"
!define VERB "Quem está usando?"
!define NOTA_OVERLAY "{8619B7CA-5F3D-4B42-9BD2-6564EC540FA5}"
!define NOTA_OVERLAY_AZUL "{F957CC66-1A09-4BA3-BEC6-DC2423FEC2B6}"
!define NOTA_OVERLAY_VERDE "{59335119-D349-4BD5-9214-51C4D6120E42}"
!define NOTA_OVERLAY_VERMELHO "{5726E06A-9DE9-4E2F-BE29-821D91C70AFC}"
!define NOTA_OVERLAY_ROXO "{FC77CB5B-F823-4296-94FC-7CE0D5FF36D7}"
!define OVL "Software\Microsoft\Windows\CurrentVersion\Explorer\ShellIconOverlayIdentifiers"
!define NOTA_INFOTIP "{48B07F02-68C8-4479-A016-D3BBD5A8059A}"
!define INFOTIP_KEY "shellex\{00021500-0000-0000-C000-000000000046}"

; programas do Windows sempre pelo caminho completo: este instalador roda como administrador, e um "powershell.exe"
; de outra pasta não pode entrar no lugar. O instalador é 32 bits: no Windows x64, $SYSDIR (System32) abre as cópias
; de 32 bits em SysWOW64, as mesmas de sempre; a pasta do PowerShell se chama v1.0 em todas as versões.
!define TASKKILL '"$SYSDIR\taskkill.exe"'
!define CERTUTIL '"$SYSDIR\certutil.exe"'
!define POWERSHELL '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -Command'
; só os módulos do próprio Windows: os da pasta Documentos do usuário não rodam como administrador
!define PSMODULOS "$$env:PSModulePath=$$PSHOME+'\Modules';"

Name "${APPNAME}"
OutFile "${OUTNAME}"
InstallDir "$PROGRAMFILES64\Utilo"
InstallDirRegKey HKLM "Software\Utilo" "InstallDir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
BrandingText "Utilo ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "Utilo"
VIAddVersionKey "FileDescription" "Instalador do Utilo"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "CompanyName" "${PUBLISHER}"
VIAddVersionKey "LegalCopyright" "Utilo"

!define MUI_ICON "utilo.ico"
!define MUI_UNICON "utilo.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_FUNCTION LaunchUtilo
!define MUI_FINISHPAGE_RUN_TEXT "Abrir o Utilo agora"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "PortugueseBR"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "O Utilo precisa do Windows 64 bits."
    Abort
  ${EndIf}
  SetRegView 64
FunctionEnd

; abre pelo explorer (como usuário normal, sem administrador)
Function LaunchUtilo
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\Utilo.exe"'
FunctionEnd

; atualização automática (/S): abre o Utilo de novo no fim, como usuário normal
Function .onInstSuccess
  ${If} ${Silent}
    Exec '"$WINDIR\explorer.exe" "$INSTDIR\Utilo.exe"'
  ${EndIf}
FunctionEnd

Function un.onInit
  SetRegView 64
FunctionEnd

!macro NotaSelo CLSID NUM COR
  WriteRegStr HKLM "Software\Classes\CLSID\${CLSID}" "" "Utilo - nota no ícone (${COR})"
  WriteRegStr HKLM "Software\Classes\CLSID\${CLSID}\InprocServer32" "" "$INSTDIR\UtiloNotas.dll"
  WriteRegStr HKLM "Software\Classes\CLSID\${CLSID}\InprocServer32" "ThreadingModel" "Apartment"
  WriteRegStr HKLM "${OVL}\          UtiloNota${NUM}" "" "${CLSID}"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved" "${CLSID}" "Utilo - nota no ícone (${COR})"
!macroend

!macro UnNotaSelo CLSID NUM
  DeleteRegKey HKLM "${OVL}\          UtiloNota${NUM}"
  DeleteRegKey HKLM "Software\Classes\CLSID\${CLSID}"
  DeleteRegValue HKLM "Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved" "${CLSID}"
!macroend

!macro ClassicVerb ROOT
  WriteRegStr HKLM "Software\Classes\${ROOT}\shell\Utilo" "MUIVerb" "${VERB}"
  WriteRegStr HKLM "Software\Classes\${ROOT}\shell\Utilo" "Icon" '"$INSTDIR\Utilo.exe",0'
  WriteRegStr HKLM "Software\Classes\${ROOT}\shell\Utilo" "MultiSelectModel" "Player"
  WriteRegStr HKLM "Software\Classes\${ROOT}\shell\Utilo\command" "" '"$INSTDIR\Utilo.exe" "%1"'
!macroend

Section "Utilo" SecMain
  SectionIn RO
  nsExec::Exec '${TASKKILL} /F /IM Utilo.exe'
  Sleep 600

  ; .NET 10 Desktop Runtime
  FindFirst $0 $1 "$PROGRAMFILES64\dotnet\shared\Microsoft.WindowsDesktop.App\10.*"
  FindClose $0
  ${If} $1 == ""
    DetailPrint "Baixando o .NET 10 Desktop Runtime da Microsoft (cerca de 55 MB)..."
    ; $PLUGINSDIR: pasta só deste instalador, com nome sorteado e fechada para quem não é administrador
    InitPluginsDir
    Delete "$PLUGINSDIR\dotnet10.exe"
    ; o caminho vai por variável de ambiente: um apóstrofo no nome do usuário quebraria o comando
    System::Call 'kernel32::SetEnvironmentVariable(t "UTILO_DOTNET", t "$PLUGINSDIR\dotnet10.exe")'
    nsExec::ExecToLog `${POWERSHELL} "${PSMODULOS} $$ErrorActionPreference='Stop'; [Net.ServicePointManager]::SecurityProtocol=3072; $$ProgressPreference='SilentlyContinue'; Invoke-WebRequest -UseBasicParsing -Uri 'https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe' -OutFile $$env:UTILO_DOTNET"`
    Pop $2
    ${If} $2 == "0"
    ${AndIf} ${FileExists} "$PLUGINSDIR\dotnet10.exe"
      ; aberto para leitura, o arquivo não pode ser trocado entre a conferência da assinatura e a execução
      DetailPrint "Conferindo a assinatura da Microsoft..."
      ClearErrors
      FileOpen $4 "$PLUGINSDIR\dotnet10.exe" r
      ${If} ${Errors}
        StrCpy $2 "aberto por outro programa"
      ${Else}
        nsExec::ExecToLog `${POWERSHELL} "${PSMODULOS} $$ErrorActionPreference='Stop'; $$s=Get-AuthenticodeSignature -LiteralPath $$env:UTILO_DOTNET; $$n=$$s.SignerCertificate.SubjectName.Format($$true) -split '\r?\n'; if ($$s.Status -ne 'Valid' -or $$n -notcontains 'O=Microsoft Corporation') { exit 2 }; exit 0"`
        Pop $2
        ${If} $2 == "0"
          DetailPrint "Instalando o .NET 10 Desktop Runtime..."
          ExecWait '"$PLUGINSDIR\dotnet10.exe" /install /quiet /norestart' $3
        ${EndIf}
        FileClose $4
      ${EndIf}
      Delete "$PLUGINSDIR\dotnet10.exe"
      ${If} $2 != "0"
        DetailPrint "O .NET baixado não tem uma assinatura válida da Microsoft ($2). Nada foi instalado."
        MessageBox MB_ICONSTOP "O .NET 10 Desktop Runtime baixado não tem uma assinatura válida da Microsoft, então ele não foi aberto e a instalação do Utilo parou. Tente de novo em outra rede ou instale o .NET manualmente em: https://dotnet.microsoft.com/download/dotnet/10.0 (opção .NET Desktop Runtime x64)." /SD IDOK
        Abort "Instalação interrompida: o .NET baixado não é confiável."
      ${EndIf}
    ${Else}
      MessageBox MB_ICONEXCLAMATION "Não consegui baixar o .NET 10 Desktop Runtime. Verifique a internet ou instale manualmente em: https://dotnet.microsoft.com/download/dotnet/10.0 (opção .NET Desktop Runtime x64)."
    ${EndIf}
  ${EndIf}

  SetOutPath "$INSTDIR"
  ; sobras de instalações anteriores (DLLs que estavam em uso): apaga as que já foram liberadas
  Delete "$INSTDIR\UtiloShell.dll.old*"
  Delete "$INSTDIR\UtiloNotas.dll.old*"
  ; a DLL do menu pode estar carregada pelo Windows: renomeia a antiga em vez de sobrescrever
  ${If} ${FileExists} "$INSTDIR\UtiloShell.dll"
    ; o Explorador pode estar com a antiga carregada: troca o nome (isso o Windows deixa) e apaga se der.
    ; Se ainda estiver em uso, fica para a próxima instalação, sem pedir para reiniciar o PC.
    System::Call 'kernel32::GetTickCount()i.r9'
    Rename "$INSTDIR\UtiloShell.dll" "$INSTDIR\UtiloShell.dll.old$9"
    Delete "$INSTDIR\UtiloShell.dll.old$9"
  ${EndIf}
  ; a DLL das notas fica carregada no Explorador: mesma coisa
  ${If} ${FileExists} "$INSTDIR\UtiloNotas.dll"
    ; o Explorador pode estar com a antiga carregada: troca o nome (isso o Windows deixa) e apaga se der.
    ; Se ainda estiver em uso, fica para a próxima instalação, sem pedir para reiniciar o PC.
    System::Call 'kernel32::GetTickCount()i.r9'
    Rename "$INSTDIR\UtiloNotas.dll" "$INSTDIR\UtiloNotas.dll.old$9"
    Delete "$INSTDIR\UtiloNotas.dll.old$9"
  ${EndIf}
  File "..\publish\Utilo.exe"
  File "..\shell\UtiloShell.dll"
  File "..\shell\UtiloNotas.dll"
  File "nota.ico"
  File "nota-overlay.ico"
  File "nota-overlay-*.ico"
  File "..\publish\Utilo.msix"
  File "utilo.cer"
  File "utilo.ico"
  ; logos do pacote do menu novo: num pacote esparso o Windows lê os arquivos do manifesto daqui da pasta de
  ; instalação, não de dentro do .msix — sem eles o submenu "Utilo" ficava sem ícone
  SetOutPath "$INSTDIR\Assets"
  File "..\package\Assets\*.png"
  SetOutPath "$INSTDIR"
  ; vídeos curtos que mostram cada função (abrem ao clicar no card)
  SetOutPath "$INSTDIR\videos"
  File "videos\*.mp4"
  File "videos\*.jpg"
  SetOutPath "$INSTDIR"
!ifdef WITH_ADDONS
  ; versão de teste: os complementos vão junto (na versão publicada eles são baixados do GitHub)
  SetOutPath "$INSTDIR\complementos"
  File "..\publish\complementos\*.zip"
  File "..\publish\complementos\catalogo.json"
  SetOutPath "$INSTDIR"
!else
  ; sobras de uma versão de teste: o catálogo e os pacotes antigos ganhariam dos publicados e não bateriam com os hashes
  RMDir /r "$INSTDIR\complementos"
!endif
  WriteUninstaller "$INSTDIR\Desinstalar Utilo.exe"

  ; menu clássico (Mostrar mais opções / Shift+F10)
  DetailPrint "Adicionando o Utilo ao menu do botão direito..."
  !insertmacro ClassicVerb "*"
  !insertmacro ClassicVerb "Directory"

  ; notas no Explorador: quadradinho no ícone e a nota na dica ao passar o mouse
  ; (só aparecem quando o complemento Notas está ligado)
  DetailPrint "Preparando as notas no Explorador..."
  ; um selo por cor (o Windows só aceita um ícone por identificador); nomes com espaços na frente para ficar
  ; entre os ~15 que o Windows carrega (em ordem alfabética), antes do OneDrive/Dropbox
  DeleteRegKey HKLM "${OVL}\   UtiloNota"
  DeleteRegKey HKLM "${OVL}\        UtiloNota"
  ReadRegStr $8 HKLM "${OVL}\          UtiloNota1" ""
  !insertmacro NotaSelo "${NOTA_OVERLAY}" "1" "amarelo"
  !insertmacro NotaSelo "${NOTA_OVERLAY_AZUL}" "2" "azul"
  !insertmacro NotaSelo "${NOTA_OVERLAY_VERDE}" "3" "verde"
  !insertmacro NotaSelo "${NOTA_OVERLAY_VERMELHO}" "4" "vermelho"
  !insertmacro NotaSelo "${NOTA_OVERLAY_ROXO}" "5" "roxo"
  WriteRegStr HKLM "Software\Classes\CLSID\${NOTA_INFOTIP}" "" "Utilo - nota na dica"
  WriteRegStr HKLM "Software\Classes\CLSID\${NOTA_INFOTIP}\InprocServer32" "" "$INSTDIR\UtiloNotas.dll"
  WriteRegStr HKLM "Software\Classes\CLSID\${NOTA_INFOTIP}\InprocServer32" "ThreadingModel" "Apartment"
  WriteRegStr HKLM "Software\Classes\*\${INFOTIP_KEY}" "" "${NOTA_INFOTIP}"
  WriteRegStr HKLM "Software\Classes\Directory\${INFOTIP_KEY}" "" "${NOTA_INFOTIP}"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved" "${NOTA_OVERLAY}" "Utilo - nota no ícone"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved" "${NOTA_INFOTIP}" "Utilo - nota na dica"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'

  ; menu novo do Windows 11: pacote de identidade assinado
  nsExec::ExecToLog '${CERTUTIL} -f -addstore TrustedPeople "$INSTDIR\utilo.cer"'
  Pop $2
  nsExec::ExecToLog `${POWERSHELL} "${PSMODULOS} Get-AppxPackage -Name '${PKGNAME}' | Remove-AppxPackage; try { Add-AppxPackage -Path '$INSTDIR\Utilo.msix' -ExternalLocation '$INSTDIR' -ForceUpdateFromAnyVersion -ErrorAction Stop; 'ok' | Out-File -Encoding utf8 '$INSTDIR\menu.log' } catch { $$_ | Out-String | Out-File -Encoding utf8 '$INSTDIR\menu.log'; exit 1 }"`
  Pop $2
  ${If} $2 != 0
    DetailPrint "O item no menu novo do Windows 11 não foi registrado (detalhes em menu.log). Ele continua em Mostrar mais opções."
  ${EndIf}

  ; o Explorador só lê os selos das notas ao abrir: oferece reiniciar agora (as janelas abertas do Explorador fecham)
  ${If} $8 == ""
  ${AndIfNot} ${Silent}
    MessageBox MB_YESNO|MB_ICONQUESTION "Para os selos das notas aparecerem nos ícones, o Explorador do Windows precisa reiniciar (as pastas abertas vão fechar). Reiniciar agora?" IDNO skipExplorer
      nsExec::Exec '${TASKKILL} /F /IM explorer.exe'
      Sleep 2500
      FindWindow $3 "Shell_TrayWnd"
      ${If} $3 == 0
        Exec '"$WINDIR\explorer.exe"'
      ${EndIf}
    skipExplorer:
  ${EndIf}

  SetShellVarContext all
  CreateShortcut "$SMPROGRAMS\Utilo.lnk" "$INSTDIR\Utilo.exe" "" "$INSTDIR\Utilo.exe" 0

  WriteRegStr HKLM "Software\Utilo" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayName" "Utilo"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${UNINSTKEY}" "Publisher" "${PUBLISHER}"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\Utilo.exe"
  WriteRegStr HKLM "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Desinstalar Utilo.exe"'
  WriteRegStr HKLM "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Desinstalar Utilo.exe" /S'
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoRepair" 1
  WriteRegStr HKLM "${UNINSTKEY}" "URLInfoAbout" "https://github.com/KevinCaldini/utilo"
  WriteRegDWORD HKLM "${UNINSTKEY}" "EstimatedSize" 2000
  ; nunca pede para reiniciar o PC: o que ficou em uso é limpo na próxima instalação
  SetRebootFlag false
SectionEnd

Section "Uninstall"
  nsExec::Exec '${TASKKILL} /F /IM Utilo.exe'
  nsExec::ExecToLog `${POWERSHELL} "${PSMODULOS} Get-AppxPackage -Name '${PKGNAME}' | Remove-AppxPackage"`
  Pop $2
  nsExec::ExecToLog '${CERTUTIL} -delstore TrustedPeople Utilo'
  Pop $2
  Sleep 600
  DeleteRegKey HKLM "Software\Classes\*\shell\Utilo"
  DeleteRegKey HKLM "Software\Classes\Directory\shell\Utilo"
  DeleteRegKey HKLM "${OVL}\   UtiloNota"
  DeleteRegKey HKLM "${OVL}\        UtiloNota"
  !insertmacro UnNotaSelo "${NOTA_OVERLAY}" "1"
  !insertmacro UnNotaSelo "${NOTA_OVERLAY_AZUL}" "2"
  !insertmacro UnNotaSelo "${NOTA_OVERLAY_VERDE}" "3"
  !insertmacro UnNotaSelo "${NOTA_OVERLAY_VERMELHO}" "4"
  !insertmacro UnNotaSelo "${NOTA_OVERLAY_ROXO}" "5"
  DeleteRegKey HKCU "Software\Classes\*\shell\UtiloNota"
  DeleteRegKey HKCU "Software\Classes\Directory\shell\UtiloNota"
  DeleteRegKey HKLM "Software\Classes\*\${INFOTIP_KEY}"
  DeleteRegKey HKLM "Software\Classes\Directory\${INFOTIP_KEY}"
  DeleteRegKey HKLM "Software\Classes\CLSID\${NOTA_OVERLAY}"
  DeleteRegKey HKLM "Software\Classes\CLSID\${NOTA_INFOTIP}"
  DeleteRegValue HKLM "Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved" "${NOTA_OVERLAY}"
  DeleteRegValue HKLM "Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved" "${NOTA_INFOTIP}"
  DeleteRegKey HKCU "Software\Utilo\Notas"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Utilo"
  SetShellVarContext all
  Delete "$SMPROGRAMS\Utilo.lnk"
  Delete "$INSTDIR\Utilo.exe"
  Delete /REBOOTOK "$INSTDIR\UtiloShell.dll"
  Delete /REBOOTOK "$INSTDIR\UtiloShell.dll.old*"
  Delete /REBOOTOK "$INSTDIR\UtiloNotas.dll"
  Delete /REBOOTOK "$INSTDIR\UtiloNotas.dll.old*"
  RMDir /r "$INSTDIR\videos"
  RMDir /r "$INSTDIR\Assets"
  Delete "$INSTDIR\nota.ico"
  Delete "$INSTDIR\nota-overlay.ico"
  Delete "$INSTDIR\nota-overlay-*.ico"
  Delete "$INSTDIR\Utilo.msix"
  Delete "$INSTDIR\utilo.cer"
  Delete "$INSTDIR\utilo.ico"
  Delete "$INSTDIR\menu.log"
  RMDir /r "$INSTDIR\complementos"
  Delete "$INSTDIR\Desinstalar Utilo.exe"
  RMDir /REBOOTOK "$INSTDIR"
  DeleteRegKey HKLM "${UNINSTKEY}"
  DeleteRegKey HKLM "Software\Utilo"
  SetShellVarContext current
  RMDir /r "$APPDATA\Utilo"
  RMDir /r "$LOCALAPPDATA\Utilo"
SectionEnd

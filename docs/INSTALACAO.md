# Instalar o TelaDois (PC e iPhone, sem conta paga)

## No PC (Windows)

1. Baixe o `TelaDois-Setup-<versão>.exe` da versão mais nova em https://github.com/Pedro3720/teladois/releases e abra. Enquanto a versão não estiver no `main`, ela aparece marcada como "Pre-release".
2. **"O Windows protegeu o computador"** (SmartScreen): **Mais informações → Executar assim mesmo**. Aparece porque o instalador não tem assinatura paga. Conferir o arquivo (opcional): `Get-FileHash <arquivo>` igual ao `.sha256` da página.
3. Aceite o pedido de administrador (é para o monitor virtual) e clique em **Instalar**. Na primeira instalação as três opções já vêm marcadas: monitor virtual, abrir com o Windows e atalho na Área de Trabalho (numa atualização, ficam as escolhas da vez anterior).
4. O instalador:
   - coloca o TelaDois em `C:\Program Files\TelaDois`, com o FFmpeg em `ffmpeg\` (não precisa instalar à parte);
   - instala o monitor virtual (Virtual Display Driver 25.7.23, conferido pelo SHA-256 e pela assinatura) e as tarefas `\TelaDois\` do Agendador. Nessa hora o Windows pergunta **"Deseja instalar este software de dispositivo?"** (fornecedor **SignPath Foundation**): clique em **Instalar**;
   - confere o driver USB da Apple; se faltar, baixa o instalador do iTunes pelo winget e instala só o **Apple Mobile Device Support** (o driver, não o iTunes), depois de conferir a assinatura da Apple. Se não der, abre a página da Apple;
   - abre o TelaDois na bandeja, perto do relógio.
5. **Atualizar:** baixe a versão nova e abra por cima; as preferências ficam.
6. **Desinstalar:** Configurações → Aplicativos → TelaDois → Desinstalar (remove também o monitor virtual). O Apple Mobile Device Support fica, porque outros programas da Apple usam; se quiser, tire em Aplicativos.

Registros: `C:\Program Files\TelaDois\logs\` (instalação) e `%LOCALAPPDATA%\TelaDois\tela-dois.log` (o app).

**PC com Controle de Aplicativos** (ex.: do trabalho): o Windows pode bloquear o instalador sem assinatura ou o script do monitor virtual. Sem o monitor virtual, o TelaDois mostra no iPhone uma cópia de um monitor.

## No Android

O painel do Android é um app web: o TelaDois do PC serve a página em `localhost:7101`, e o cabo USB (com `adb reverse`) leva essa porta até o celular. Não precisa da Play Store nem de APK.

1. **Depuração USB no celular:** Configurações, Sobre o telefone, Informações do software, toque 7 vezes em **Número de compilação**. Volte, abra **Opções do desenvolvedor** e ligue **Depuração USB**.
2. **adb no PC:** `winget install Google.PlatformTools`. O TelaDois procura o `adb.exe` no PATH e em `%LOCALAPPDATA%\Android\Sdk\platform-tools`; para usar outro, ponha o caminho em `AdbPath` no `%LOCALAPPDATA%\TelaDois\settings.json`.
3. **Cabo:** ligue o celular e aceite **"Permitir depuração USB?"** com **Sempre permitir**. A bandeja mostra o estado:
   - `Android: <modelo> conectado`: pronto;
   - `Android: aceite a depuração USB no celular`: falta aceitar o aviso (se ele não aparecer, tire e recoloque o cabo);
   - `Android: nenhum celular no cabo`: o Windows não vê o celular (cabo só de carga, ou depuração desligada);
   - `Android: adb não encontrado`: falta o passo 2.
4. **Instalar o painel:** no Chrome do celular abra `localhost:7101`, toque nos três pontos e em **Instalar app** (ou **Adicionar à tela inicial**, Instalar). Abra pelo ícone **TelaDois** e deite o celular. Permita a localização se quiser a temperatura.
5. **Uso:** deslize para o lado para a página de música. Depois de 60 s sem toque a tela fica preta; um toque acende.

Dicas:
- Se o scrcpy também estiver instalado, deixe os dois usando o mesmo adb (variável de usuário `ADB` apontando para o `adb.exe` do platform-tools), senão um derruba o servidor do outro.
- Depois de atualizar o TelaDois, abra o painel uma vez com o cabo ligado para ele guardar a versão nova.

## No iPhone

Desde 2026-10-18 o jeito principal é o **xtool**, que roda no Ubuntu do WSL e usa o serviço da Apple do Windows. O **Sideloadly** (mais abaixo) fica como alternativa: naquele dia o login dele na Apple falhou com um erro 404.

### Com o xtool (principal)

**Uma vez só** (já feito no PC do `D:\Downloads\Teladois`):
1. iTunes e iCloud versão "web" (veja abaixo), WSL com Ubuntu e, em `%USERPROFILE%\.wslconfig`:
   ```
   [wsl2]
   networkingMode=mirrored
   ```
2. No Ubuntu: xtool 1.22.2 (AppImage de https://github.com/xtool-org/xtool extraído em `/opt/xtool`, link em `/usr/local/bin/xtool`), `sudo apt install zip unzip` e o arquivo `/etc/profile.d/xtool-usbmuxd.sh` com `export USBMUXD_SOCKET_ADDRESS=127.0.0.1:27015`. O script `tools/wsl/instalar-xtool.sh` faz tudo isso e confere o SHA-256: `wsl -d Ubuntu -- bash "/mnt/<pasta do repositório>/tools/wsl/instalar-xtool.sh"` (ele pede a senha do Ubuntu).
3. `xtool auth login` no Ubuntu, com o seu Apple ID. Você digita a senha e o código de 6 dígitos.
4. Na primeira instalação o xtool pode pedir para **revogar o certificado** antigo (o do Sideloadly). Respondendo `yes`, os apps instalados pelo Sideloadly param de abrir até serem reinstalados.

**A cada nova versão** (iPhone no cabo e desbloqueado), no PowerShell:
```
wsl -d Ubuntu -- bash -lc 'xtool install --usb /mnt/d/Downloads/Teladois/builds/<pasta>/TelaDois.ipa'
```
O `bash -lc` é obrigatório: sem ele o xtool não acha o serviço da Apple e fica em "Waiting for device to be connected...". O fim certo é `Successfully installed!`. Se aparecer "Desenvolvedor não confiável", confie de novo em Ajustes → Geral → VPN e Gerenciamento de Dispositivos.

### Com o Sideloadly (alternativa)

Usa o **Sideloadly** no Windows e um **Apple ID grátis**.

#### Uma vez só

1. **iTunes e iCloud: use as versões "web", do site da Apple.**
   O Sideloadly só funciona com o iTunes e o iCloud instalados pelos instaladores do site da Apple, **não** com as versões da Microsoft Store.
   - Se você já tem **iTunes**, **iCloud** ou **Dispositivos Apple** instalados pela Microsoft Store, **desinstale antes** (Configurações → Aplicativos).
   - Os links corretos dos instaladores ficam na seção de requisitos de https://sideloadly.io (não baixe de outro lugar).
2. **Instale o Sideloadly**: https://sideloadly.io (versão Windows).
3. **Conecte o iPhone** ao PC com um cabo que transmita dados (alguns cabos só carregam).
   - Desbloqueie o iPhone, toque em **Confiar neste computador** e digite o código do iPhone.
   - Mantenha o iPhone desbloqueado até ele aparecer no Sideloadly.

#### A cada nova versão

1. **Pegue o `TelaDois.ipa` mais recente.**
   - O Claude baixa para você; ou
   - GitHub → Actions → `ios-build` → última execução verde → artefato `TelaDois-ipa` (é preciso estar logado no GitHub). Descompacte o `.zip`.
2. **No Sideloadly:** arraste o `TelaDois.ipa`, escolha seu iPhone, digite seu **Apple ID** e clique **Start**.
   - O Sideloadly vai pedir a **senha do Apple ID** e, depois, um **código de verificação de 6 dígitos** que a Apple envia para os seus aparelhos Apple. Digite os dois.
   - Dica opcional: use um **Apple ID secundário** só para isso, já que a senha é digitada numa ferramenta de terceiros.
3. **Na primeira instalação, no iPhone:**
   - **Ajustes → Privacidade e Segurança → Modo Desenvolvedor → ativar.** Essa opção **só aparece depois da primeira instalação**. O iPhone reinicia; depois do reinício, confirme **Ativar** e digite o código do iPhone.
   - **Ajustes → Geral → VPN e Gerenciamento de Dispositivos →** toque no seu Apple ID → **Confiar**. Se você abrir o app antes disso, aparece "Desenvolvedor não confiável".
4. **Abra o TelaDois.**

#### Validade

- Com Apple ID grátis, o app **para de abrir após 7 dias**. Para renovar, repita "A cada nova versão" **com o mesmo Apple ID** (os dados do app são mantidos).
- Limites da conta grátis: até **3 apps** instalados assim ao mesmo tempo e **10 App IDs por semana**.
- Alternativa: o Sideloadly tem **renovação automática** (veja as opções do próprio Sideloadly).

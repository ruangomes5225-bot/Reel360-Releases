# Reel360 0.4.0 — build neste repositório

Este repositório (`ruangomes5225-bot/Reel360-Releases`) acumula dois
papéis, por decisão do dono do projeto:

1. **Canal OTA/Pages** (o papel original): `manifest-v2.json`,
   `index.html`, `README.md` e `.nojekyll` na raiz. O Xbox consulta o
   manifesto para saber se há atualização. **O build não altera esses
   arquivos.**
2. **Código-fonte + build** (novo): tudo em `src/`, `docs/` e
   `.github/workflows/`. Como o repositório é público, o código-fonte
   fica visível para qualquer pessoa.

## Estrutura

```
(raiz do repositório)
├── manifest-v2.json                canal OTA — NÃO alterar no build
├── index.html / README.md          página do Pages — idem
├── .nojekyll
├── .github/workflows/build-xbox.yml
├── .gitignore
├── docs/
│   └── BUILD.md                    este arquivo
└── src/
    ├── assets.tar.gz.b64           assets binários em base64 (ver abaixo)
    └── Reel360/
        ├── Reel360.csproj          Adk360.Sdk/1.0.2, net10.0, Adk360Media
        ├── *.cs                    fontes da 0.4.0 (FilmsView,
        │                           PartyKaraoke, LyricsService etc.)
        ├── Assets/Movies/          SOURCES-PTBR.txt (+ 5 capas via b64)
        ├── Assets/Previews/        17 previews (via b64)
        ├── SplashScreenImage.png   splash 509×170 (via b64)
        ├── Streaming/README-PTBR.txt
        ├── INSTALACAO-PTBR.txt     instalação manual única da 0.4.0
        ├── CREDITOS-PTBR.txt       crédito Xbox360ADK + licenças
        └── Licenses/               licença do kit, terceiros e runtime
```

## Assets binários em base64 (rota temporária)

O código foi subido por um mecanismo de snapshot que só aceita arquivos
de texto UTF-8 — binários (`.jpg`/`.png`) não passam. Por isso as 22
capas/previews e o `SplashScreenImage.png` viajam empacotados em
`src/assets.tar.gz.b64` (tar.gz determinístico, base64 com quebra de
76 colunas), e o workflow decodifica e extrai em `src/Reel360/` antes
de compilar. O `.gitignore` impede versionar os arquivos decodificados
enquanto essa rota existir.

Isso é **temporário**: assim que um push git normal for possível
(clone local com credenciais do dono), os binários devem entrar como
arquivos de verdade em `src/Reel360/Assets/...` e
`src/Reel360/SplashScreenImage.png`, o `assets.tar.gz.b64` e o passo de
extração do workflow devem ser removidos, e as regras correspondentes
do `.gitignore` também.

Para extrair localmente e compilar na mão:

```sh
base64 -d src/assets.tar.gz.b64 | tar -xzf - -C src/Reel360
dotnet build src/Reel360/Reel360.csproj -c Release
# pacote em src/Reel360/bin/Release/xbox
```

## Decisões herdadas da preparação original

- **Projeto via NuGet** (`<Project Sdk="Adk360.Sdk/1.0.2">`): o SDK traz
  Adk360.Platform/Controls, runtime Xenon, `adkmedia.dll` (via
  `Adk360Media=true`) e fixa **Avalonia 12.2.1 exato**; por isso não há
  `PackageReference` de Avalonia no csproj.
- **Fontes na raiz do projeto**, namespace `Reel360`; versão/empresa/
  produto nas propriedades do csproj (0.4.0, em sincronia com
  `UpdateService.CurrentVersion`).
- **Splash recuperado** do `splash.raw` do pacote 0.3.15 (roundtrip
  byte a byte verificado na preparação).
- **`app.txt`/`names.txt`/`files.txt`** são gerados pelo build do kit —
  não vão no repositório.
- **Library de demonstração excluída** (MP4s do Tomate): instalação
  manual e OTA preservam a `Library` existente do usuário; mantém o
  repositório leve.
- **Crédito Xbox360ADK visível** (PolyForm Noncommercial + condição do
  kit): rodapé da tela inicial + `CREDITOS-PTBR.txt` + `Licenses/`.
- **Chave de assinatura**: só a **pública** está no código
  (`UpdateService.PublicKeyPem`). A privada nunca vai ao GitHub; o
  `.gitignore` bloqueia `*.pem`/`*.key`/`*private*` e o workflow falha
  se achar chave privada na saída do build.

## Workflow (`.github/workflows/build-xbox.yml`)

- `ubuntu-latest` + `actions/setup-dotnet@v4` com `10.0.x`.
- Dispara em `workflow_dispatch` e em push na `main` que toque `src/**`
  ou o próprio workflow. Permissões só de leitura (`contents: read`).
- Extrai os assets do base64, faz `dotnet restore` + `dotnet build
  -c Release` → pacote em `src/Reel360/bin/Release/xbox`.
- Confere arquivos obrigatórios (`default.xex`, `Reel360.dll`,
  `adkmedia.dll`, `app.txt`, `splash.raw`, textos) e ausência de chave
  privada; monta `Reel360-0.4.0-Xbox360.zip` com a pasta `Reel360/` na
  raiz + arquivo `.sha256`.
- Sobe ZIP e pasta do pacote **só como artifact** (30 dias), para
  revisão. **Não publica release, não atualiza `manifest-v2.json`, não
  publica catálogo e não assina nada** — publicação é passo manual
  separado, depois de revisar o artifact e testar no hardware.

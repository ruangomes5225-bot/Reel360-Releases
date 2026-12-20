REEL360 0.4.0 — FILMES EM STREAMING

A área FILMES toca filmes gratuitos e legais (domínio público ou licença
livre) direto da nuvem, sem salvar o filme no HD/USB do Xbox. A reprodução
usa MP4 H.264/AAC com pedidos HTTP Range (206); assistir consome internet.

Catálogo
- Por padrão, o app baixa o catálogo remoto do projeto:
  https://ruangomes5225-bot.github.io/Reel360-Releases/catalogo-filmes.json
  (formato v2: categorias/fileiras e capas remotas; v1 continua aceito).
- Para usar outro catálogo, crie Streaming/catalog-url.txt ao lado do app
  com a URL do JSON. Para desligar o catálogo remoto, escreva "off" nesse
  arquivo. Sem rede ou com catálogo inválido, o app mostra os 5 filmes
  embutidos: O Grande Roubo do Trem (1903), Safety Last! (1923),
  The Boat (1921), The Balloonatic (1923) e Neighbors (1920).
- Cada título do catálogo declara direitos ("public-domain" com fonte
  verificável, ou "authorized") e a página da fonte. Nenhum filme
  comercial sem licença entra no catálogo.

Controles na área FILMES
Setas navegam (esquerda/direita na fileira, cima/baixo troca de fileira),
LB/RB pula uma página, A abre os detalhes, START assiste direto,
X busca por título, Y troca de área e B volta.

Fontes das capas embutidas: Assets/Movies/SOURCES-PTBR.txt.
Créditos e licenças: CREDITOS-PTBR.txt na raiz do pacote.

# Holograma

Um widget para Windows que projeta uma imagem ou um vídeo como holograma na área de trabalho.

![Holograma ligando e projetando um astronauta](docs/holograma.gif)

Ele fica atrás das janelas, como parte do papel de parede. É um único `.exe`: não precisa instalar nada, nem o Rainmeter.

## O que ele faz

- **Imagem, GIF ou vídeo:** PNG, JPG, WEBP, GIF animado, MP4 e outros formatos que o Windows reconhece.
- **Recorte automático:** reconhece a pessoa na foto e tira o fundo, com cabelo e tudo. Se a foto for uma cena, como um show, mostra a imagem inteira.
- **Animação:** o disco gira, os raios cintilam, uma linha de varredura passa pela imagem e o sinal falha de vez em quando.
- **Cores:** seis prontas, mais um seletor com prévia ao vivo.
- **Leve:** cerca de 0,3% do processador com uma imagem. A animação pausa quando uma janela cobre o holograma.

![O holograma em azul, ciano, verde, roxo, vermelho e âmbar](docs/cores.png)

## Como usar

1. Baixe o `Holograma.exe` em [Releases](../../releases).
2. Coloque em uma pasta sua, por exemplo `Documentos\Holograma`. As preferências ficam em uma subpasta `dados`, ao lado dele.
3. Abra. O holograma aparece no canto inferior esquerdo da tela.

O programa não tem assinatura digital, então o Windows pode mostrar um aviso na primeira vez. Se preferir, [compile você mesmo](#compilar).

| Para | Faça |
|---|---|
| Abrir o menu | Clique com o botão direito no holograma ou no ícone perto do relógio |
| Trocar a imagem | **Trocar imagem ou vídeo…**, ou arraste um arquivo para cima do holograma |
| Mover | Arraste com o botão esquerdo |
| Mudar o tamanho | **Tamanho** no menu, ou Ctrl + rolagem do mouse |
| Mostrar ou tirar o fundo da foto | **Remover fundo** (vale só para a imagem atual) |
| Não mover sem querer | **Travar no lugar** |
| Abrir junto com o computador | **Iniciar com o Windows** |

## Privacidade

Tudo acontece no seu computador, inclusive o recorte da pessoa. O programa não acessa a internet.

Ele guarda uma cópia da imagem escolhida na pasta `dados`. Vídeos não são copiados: se você mover ou apagar o arquivo original, o holograma volta para a imagem de demonstração.

## Requisitos

- Windows 10 (versão 1809 ou mais nova) ou Windows 11, 64 bits. Testado no Windows 11.
- .NET Framework 4.8, que já vem no Windows 11 e nas versões recentes do Windows 10.

## Compilar

O compilador já vem no Windows. Na pasta do projeto, rode:

```powershell
powershell -ExecutionPolicy Bypass -File codigo\compilar.ps1
```

O `Holograma.exe` aparece na raiz do projeto. Se o holograma estiver aberto, feche antes, porque o Windows não deixa substituir um programa em uso.

## Como funciona

| Arquivo em `codigo` | Papel |
|---|---|
| `Programa.cs` | Início, menu, ícone perto do relógio e troca de mídia |
| `Janela.cs` | Janela transparente presa à área de trabalho, visível até com Win+D |
| `Apoio.cs` | Janela invisível que recebe o foco para o menu e as janelas de escolha |
| `Projecao.cs` | Desenho da moldura, do disco, dos raios e das animações |
| `Revelador.cs` | Transforma a imagem em luz: brilho vira cor e transparência |
| `Recorte.cs` | Separa a pessoa do fundo e decide se o recorte faz sentido |
| `Midia.cs` | Abre fotos, GIFs e vídeos |
| `Paleta.cs`, `JanelaCor.cs` | Cores prontas e seletor de cor |
| `Config.cs` | Preferências |

O recorte usa o modelo [MODNet](https://github.com/ZHKKKe/MODNet) pelo Windows ML, que já faz parte do Windows. Os scripts `gerar-demo.ps1`, `gerar-icone.ps1` e `preparar-imagens.ps1` recriam as imagens que vão dentro do programa.

## Limitações

- O recorte foi feito para pessoas. Com objetos ou desenhos ele pode errar; desmarque **Remover fundo** nesses casos.
- Vídeos aparecem sempre com o fundo.
- Com vídeo, o uso de memória fica perto de 300 MB.

## Licença

O código está sob a [licença MIT](LICENSE). Ela não cobre:

- **O modelo MODNet** (`codigo/modelo`), de Zhanghan Ke e outros, sob a [licença Apache 2.0](codigo/modelo/LICENSE-APACHE-2.0.txt).
- **As artes da moldura e do projetor** (`codigo/originais` e as camadas geradas a partir delas), que pertencem aos seus autores.

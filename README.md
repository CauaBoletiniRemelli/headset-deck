# Headset Deck (não oficial)

Aplicativo gratuito e de código aberto para configurar headsets da linha H2015 Pro (e modelos que usam o mesmo chip) no Windows,
com uma interface moderna no lugar do software original.

> **Projeto independente.** Não é afiliado, endossado nem mantido pelo fabricante do headset.
> Nomes de produtos são usados apenas para indicar compatibilidade. Este repositório não contém
> código, imagens, chaves nem arquivos do software original.

## Download

Baixe a versão mais recente na página [**Releases**](../../releases/latest):

| Arquivo | Para quem |
|---|---|
| `HeadsetDeck-x.y.z-Setup.exe` | **Recomendado.** Instalador em português: você escolhe a pasta, ganha atalho no Menu Iniciar e desinstala em *Configurações → Aplicativos*. Não exige administrador. |
| `HeadsetDeck-x.y.z-portable.exe` | Versão portátil: um único arquivo que roda de qualquer pasta ou pendrive, sem instalar nada. |

Requer Windows 10 (1809) ou mais recente, 64 bits. Não é preciso instalar o .NET.

> **"O Windows protegeu o computador"?** O executável ainda não tem assinatura digital, que é paga, e por isso o
> SmartScreen avisa na primeira vez. Clique em **Mais informações → Executar assim mesmo**. Se quiser conferir que o
> arquivo é o original, compare o SHA-256 (`Get-FileHash arquivo.exe` no PowerShell) com o publicado na release.

Antes de abrir o Headset Deck, feche o software original do fabricante: só um programa pode controlar o headset por vez.

## Recursos

- Volume geral, mudo e balanço esquerdo/direito
- Volume e mudo do microfone, com medidor de entrada
- Retorno de voz (ouvir o próprio microfone) e volume do retorno
- Modo de som, um por vez, como o headset exige:
  - **Equalizador**: 5 predefinições e um personalizado, ajustado no modo **simples**
    (graves, corpo, clareza e brilho) ou no **avançado**, faixa por faixa nas 10 bandas, com
    predefinições próprias que você salva, importa e exporta para compartilhar
  - **Ambiente**: ar livre, sala de estar, teatro, jogo
  - **Surround 7.1** virtual
- Nível de bateria e indicação de carregamento
- Tema claro, escuro ou seguindo o Windows
- Roda em segundo plano, com ícone na bandeja, e pode iniciar com o Windows

### Por que deixar o app aberto

O headset volta ao padrão de fábrica sempre que perde energia: ao ser desconectado, ao desligar o computador e,
em alguns casos, ao reiniciá-lo. Ele fica sem modo de som ativo e com o retorno de voz **ligado**
(detalhes em [docs/protocolo.md](docs/protocolo.md#memória-do-aparelho)).

Com o Headset Deck rodando, suas configurações voltam sozinhas: modo de som, equalizador e retorno de voz.
Fechar a janela deixa o app na bandeja, ao lado do relógio. Para sair de vez, clique no ícone com o botão direito
e escolha **Sair**. Em **Configurações** dá para desligar isso e escolher iniciar com o Windows.


## Modelos

| ID USB | Modelo | Situação |
|---|---|---|
| `373B:11CB` | H2015 Pro | ✅ testado |
| `373B:11CA` | ? | 🧪 experimental |
| `373B:1203` | ? | 🧪 experimental |
| `373B:1204` | ? | 🧪 experimental |
| `3206:0861` | ? | 🧪 experimental |
| `3206:0871` | ? | 🧪 experimental |
| `3206:0881` | ? | 🧪 experimental |

Esses IDs são os mesmos que o software original aceita, então devem usar o mesmo protocolo.
Os IDs pertencem ao fabricante do chip, não à marca do headset, por isso o mesmo hardware pode ser vendido
com outros nomes. Modelos experimentais funcionam, mas o app mostra um aviso até alguém confirmar.

Para saber o ID do seu headset: Gerenciador de Dispositivos → o headset → Propriedades → Detalhes →
"IDs de hardware" (`VID_xxxx&PID_yyyy`).

## Compilar

Requer o .NET 10 SDK.

```
dotnet build
dotnet run --project src/HeadsetConfig.App
```

O app original do fabricante precisa estar fechado, porque só um programa pode usar a porta de controle por vez.

### Gerar os arquivos de distribuição

```
powershell -ExecutionPolicy Bypass -File build.ps1
```

Gera em `artifacts\` a versão portátil e o instalador (este precisa do [Inno Setup 6](https://jrsoftware.org/isinfo.php)).
A versão é definida em `Directory.Build.props`.

### Lançar uma versão

As releases são publicadas pelo GitHub Actions (`.github/workflows/release.yml`):

1. Mude `<Version>` em `Directory.Build.props` (ex.: `0.3.0`) e faça commit.
2. Crie e envie a tag correspondente:
   ```
   git tag v0.3.0
   git push origin v0.3.0
   ```

O GitHub roda os testes, gera o instalador e a versão portátil e publica a release com os SHA-256 e a lista de mudanças.
Versões `0.x` saem como *pre-release*. Se a tag não bater com a versão do projeto, nada é publicado.
A cada push, o workflow `CI` compila e roda os testes.

## Estrutura

- `src/HeadsetConfig.Core`: detecção do dispositivo, áudio do Windows, protocolo serial (`Headset`), lista de modelos (`DeviceLocator`)
- `src/HeadsetConfig.App`: interface WPF (tema Fluent)
- `tools/SerialProbe`: ferramenta de linha de comando para investigar o protocolo
- `assets/HeadsetDeck.ico`: ícone do app, gerado por `tools/make-icon.ps1` (rode de novo após mudar o desenho)
- `installer/`: script do instalador (Inno Setup)
- `tests/`: testes automatizados do Core
- `.github/`: CI e releases automáticas
- `docs/protocolo.md`: formato dos pacotes

### SerialProbe

```
dotnet run --project tools/SerialProbe -- status   # lê o estado de todos os módulos
dotnet run --project tools/SerialProbe -- raw      # console interativo em hex
dotnet run --project tools/SerialProbe -- driver   # testa o driver contra o aparelho
```

## Contribuindo

Tem um dos modelos experimentais, ou um headset parecido que o app não reconhece?

1. Feche o app original e o Configurador.
2. Rode `dotnet run --project tools/SerialProbe -- status` e copie a saída.
3. Abra uma issue dizendo o modelo do headset (nome na caixa), o ID USB e o que funcionou ou não no app.

Com isso dá para marcar o modelo como testado, ou ajustar o suporte se o formato for diferente.

## Licença

Copyright © 2026 Cauã Boletini Remelli

Este programa é software livre: você pode redistribuí-lo e/ou modificá-lo sob os termos da
GNU General Public License, publicada pela Free Software Foundation, na versão 3 da licença
ou (a seu critério) em qualquer versão posterior.

Este programa é distribuído na esperança de que seja útil, mas SEM NENHUMA GARANTIA, nem mesmo
a garantia implícita de COMERCIALIZAÇÃO ou ADEQUAÇÃO A UM PROPÓSITO ESPECÍFICO. Veja a
GNU General Public License para mais detalhes.

O texto completo está em [`LICENSE`](LICENSE). Contribuições enviadas a este projeto são aceitas
sob a mesma licença.

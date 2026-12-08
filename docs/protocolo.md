# Protocolo serial (H2015 Pro e compatíveis)

Documentação feita para interoperabilidade e validada contra um headset real
(USB `373B:11CB`, firmware com resposta de EQ de 12 bytes). Os outros IDs listados no README
usam o mesmo software original e, portanto, o mesmo protocolo.

## Transporte

- O headset expõe uma porta serial USB (CDC) na interface `MI_05`. A porta COM é atribuída pelo Windows.
- O baud rate é irrelevante, porque é USB CDC.
- **Não há handshake obrigatório.** Leituras e escritas funcionam logo após abrir a porta.
- Só um programa pode abrir a porta por vez.

## Quadro

Todo quadro tem **64 bytes**, nos dois sentidos:

```
[tam] [módulo] [sub] [parâmetros…] [zeros até completar 64]
tam = quantidade de parâmetros + 2
```

| Módulo | Valor |
|---|---|
| Sistema | `00` |
| Fone | `01` |
| Microfone | `02` |
| Equalizador | `03` |
| Ambiente (efeito) | `04` |
| Surround | `05` |

| Subcomando | Significado |
|---|---|
| `00` | Ler tudo. Parâmetros `01 00`. A resposta tem o mesmo módulo e subcomando. |
| `20` | Gravar tudo. A resposta é `[módulo] 20` com um byte de status. |
| `21`..`24` | Gravações individuais. Na prática o aparelho **ignora** esses comandos; use `20`. |
| `sub \| 80` | Notificação espontânea do aparelho. Ele envia várias periodicamente. |

Comandos enviados colados um no outro podem ser descartados. Deixe ~20 ms entre eles.

## Módulos

### Sistema (`00`)
- `03` bateria. Enviar `[00]`. A resposta é `[erro] [nível]`: `erro ≠ 0` quer dizer indisponível;
  `nível & 7F` = porcentagem e `nível & 80` = carregando.
- As notificações `02` e `04` aparecem periodicamente. O significado ainda não foi identificado.

### Fone (`01`)
`[mudo] [volume] [esquerdo] [direito]`, de 0 a 100. O app usa o mixer do Windows para isso.

### Microfone (`02`)
`[mudo] [volume] [retorno ligado] [volume do retorno]`, de 0 a 100.
A gravação (`20`) exige os 4 bytes. Repita os dois primeiros com os valores lidos.

### Modos de som: EQ, Ambiente e Surround

Os três são **mutuamente exclusivos**: gravar qualquer um deles o torna o modo ativo e
desativa os outros dois. Isso é feito pelo próprio aparelho.
Na leitura, o primeiro byte de cada um indica se ele é o modo ativo.

| Módulo | Leitura (`00`) | Gravação (`20`) |
|---|---|---|
| EQ (`03`) | `[ativo] [preset] [10 ganhos]` | `[preset] [10 ganhos]` |
| Ambiente (`04`) | `[ativo] [ambiente]` | `[ambiente]` |
| Surround (`05`) | `[ativo] [ligado] [reservado]` | `[ligado] [reservado]` |

- Preset de EQ: `0` Clássico, `1` Jazz, `2` Rock, `3` Balada, `4` Pop, `5` Personalizado.
  Os presets são aplicados pelo aparelho; os ganhos enviados só valem para o `5`.
- Ganhos: byte com sinal, de −12 a +12 dB, nas bandas 32, 64, 125, 250, 500 Hz, 1, 2, 4, 8 e 16 kHz.
- Ambiente: `0` Ar livre, `1` Sala de estar, `2` Teatro, `3` Jogo.

## Memória do aparelho

**O headset não guarda nenhuma configuração quando perde energia.** Testado em 08/12/2026 no `373B:11CB`:
gravamos valores fáceis de reconhecer, desconectamos o USB por ~10 s e lemos de novo.

| | Gravado | Após reconectar |
|---|---|---|
| Microfone (`02`) | `00 64 00 25` (retorno desligado, volume 37) | `00 64 01 64` (retorno **ligado**, volume 100) |
| EQ (`03`) | ativo, personalizado, +1 dB em 32 Hz e 16 kHz | `00 05` + ganhos zerados (**inativo**) |
| Ambiente (`04`) / Surround (`05`) | inativos | inativos |

Ou seja, ao ligar:

- **Nenhum modo de som fica ativo.** Os bytes "ativo" de EQ, ambiente e surround vêm todos `00`.
- **O retorno de voz liga**, com volume 100: a pessoa passa a ouvir o próprio microfone.
- Os ganhos do EQ personalizado voltam a zero.

Enquanto o aparelho continua com energia, tudo se mantém mesmo com a porta fechada: fechar o app não desfaz nada.
O volume e o balanço do fone ficam no mixer do Windows, e o Windows os guarda.

Por isso o app salva as escolhas do usuário (`%APPDATA%\HeadsetDeck\settings.json`, chave `Headset`) e as
regrava quando o headset é conectado, se o estado lido for diferente. Os modos inativos são gravados antes e o ativo
por último, para cada um guardar a escolha feita. A reconexão é detectada pelos avisos `WM_DEVICECHANGE`
das interfaces com o VID/PID do headset. A lista de portas COM não serve para isso: enquanto o app mantém a porta
aberta, ela continua na lista mesmo com o aparelho desconectado.

Não testado: se suspender ou reiniciar o computador sem desconectar o headset também corta a energia.
Isso varia com a placa-mãe. O app reconecta ao voltar da suspensão, por precaução.

## Firmware antigo (não testado)

Descrito a partir do comportamento do software original. É identificado pela resposta de 61 bytes à leitura do EQ.

- **Sem byte "ativo"** em nenhum dos três modos: o aparelho não informa qual modo está ligado.
  O app só sabe o modo depois de escolher um.
- EQ, leitura: `[preset] [50 bytes: faixas dos presets] [10 ganhos do personalizado]`.
- EQ, gravação: `21 [preset]` e, para o personalizado, também `22 [10 ganhos]`.
- Ambiente, leitura: `[ambiente]`. A gravação é igual à do firmware atual.
- Surround: o estado chega por notificação (`A0`, com `[ligado] [extras…]`). Na gravação o app original manda `[ligado] 00 01 02`.

## Arquivo de predefinições de EQ (do app, não do headset)

Usado na exportação, na importação e no armazenamento local (`%APPDATA%\HeadsetDeck\eq-presets.json`):

```json
{
  "format": "headset-deck-eq",
  "version": 1,
  "bands_hz": [32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000],
  "presets": [
    { "name": "Graves", "gains_db": [6, 4, 2, 0, 0, 0, 0, 0, 0, -3] }
  ]
}
```

`gains_db` tem 10 inteiros, um por faixa em `bands_hz`. Na importação, valores fora de −12…+12 são ajustados ao limite,
nomes com mais de 40 caracteres são cortados, e nomes repetidos ganham " (2)", " (3)"…
`bands_hz` é informativo. Arquivos com `version` maior que a suportada são recusados com um pedido para atualizar o app.

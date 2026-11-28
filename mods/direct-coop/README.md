# Direct Co-op

## Русский

Мод добавляет кнопку **Создать P2P лобби** в меню **Отправиться вместе**. Приватное Steam-лобби поддерживает до четырёх игроков. После принятия штатного приглашения игра подключается к IPv4-адресу хоста по TCP.

1. Установите и включите одинаковую версию мода у всех игроков. [Сборка и установка](../build.md#direct-co-op)
2. Подключите все ПК к общей приватной сети. Мод находит IPv4 хоста на интерфейсе Tailscale автоматически. Для другой сети откройте настройки мода на ПК хоста и укажите локальный адрес в поле **IPv4 хоста**. Хост принимает игровой трафик на TCP-порту `47770`.
3. Хост нажимает **Создать P2P лобби**, а затем штатную кнопку **Пригласить** в лобби. Гости принимают приглашение в Steam.

В Tailscale команда `tailscale status` показывает маршрут до второго ПК. При `direct` игровые пакеты идут напрямую, при `relay` они проходят через ретранслятор Tailscale.

## English

**Create P2P Lobby** in the co-op menu creates a private Steam lobby for up to four players. When a guest accepts the regular Steam invite, the game connects to the host's IPv4 address over TCP.

1. Install and enable the same version of the mod for every player. [Build and install](../build.md#direct-co-op)
2. Connect all PCs to the same private network. The mod detects the host's Tailscale IPv4 automatically. For another network, open the mod settings on the host and enter the local address in **Host IPv4**. The game listens on TCP port `47770`.
3. The host clicks **Create P2P Lobby**, then uses the usual **Invite** button in the lobby. Guests accept the invite in Steam.

In Tailscale, run `tailscale status` to check the route. A `direct` connection sends packets peer to peer. A `relay` connection uses a Tailscale relay.

## Демонстрация / Gameplay

![Кнопка «Создать P2P лобби» в меню кооператива / Create P2P Lobby button in the co-op menu](images/coop-menu.png)

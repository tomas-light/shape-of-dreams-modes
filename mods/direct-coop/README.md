# Direct Co-op

## Русский

Создайте приватное P2P-лобби для 1–4 игроков и пригласите друзей через Steam. Установите одну версию мода у всех участников. Игра использует Steam для прямого соединения или ретрансляции. При входе в комнату каждый видит, кто ещё загружается. Хост может продолжать ждать или отключить задержавшегося гостя.

[Сборка и установка](../build.md#direct-co-op). Хост выбирает **Отправиться вместе → Создать P2P лобби**, указывает режим «Форма снов» или «Лимб» и подтверждает создание. Для «Лимба» у участников должен быть открыт этот режим. В лобби нажмите **Пригласить**, выберите персонажей и настройте забег как обычно.

**Совместный тест.** Сыграйте с одной парой ПК сначала в обычном лобби с модом у обоих, затем в приватном P2P-лобби. На каждом маршруте пройдите старт и две комнаты. **F8** показывает транспорт, маршрут Steam и пинг при наличии соединения. В момент заметной задержки нажмите **F9** — метка попадёт в журнал этого ПК. После теста возьмите свежий `.log` с обоих ПК из `%USERPROFILE%\AppData\LocalLow\Lizard Smoothie\Shape of Dreams\DirectCoop\Logs`. Файлы содержат время UTC, роли, имена игроков, Steam ID, идентификатор лобби, смены сцен, подтверждения готовности, задержки кадров и сетевые показатели. Если файл отсутствует или обрывается во время игры, сохраните также `Player.log` из папки игры в LocalLow до следующего запуска.

В комнатах «Лимба» в списке участников видно, кто ещё загружает оформление. Когда декорации готовы у всех, игра снимает экран загрузки. Бой начинается после подтверждения готовности всех игроков.

Кнопка «Продолжить» в главном меню возобновляет приватное P2P-лобби, если забег был сохранён с Direct Co-op 0.2.5 или новее. Более ранние совместные сохранения открываются через обычный кооператив.

## English

Create a private P2P lobby for 1–4 players and invite friends through Steam. Everyone needs the same mod version. Steam connects peers directly or through a relay. On room entry everyone sees who is still loading. The host can keep waiting or disconnect a delayed guest.

[Build and install](../build.md#direct-co-op). Select **Create P2P Lobby** in the co-op menu, choose **Shape of Dreams** or **Limbo**, then confirm. Everyone needs to have unlocked Limbo to play it. In the lobby, select **Invite**, choose heroes and configure the run as usual. Compare a normal lobby and a P2P lobby with the same players. Press **F8** for network details and **F9** to mark a delay. If the trace is missing or stops early, save Player.log from the game folder in LocalLow before relaunching. Keep both clients’ latest logs from `%USERPROFILE%\AppData\LocalLow\Lizard Smoothie\Shape of Dreams\DirectCoop\Logs`.

In Limbo rooms, the player list shows who is still loading the scenery. The loading screen fades when everyone's decorations are ready. Combat starts once every player can see the room.

Use **Continue** in the main menu to resume a private P2P run saved with Direct Co-op 0.2.5 or later. Older multiplayer saves use the game's regular co-op connection.

## Deutsch

Erstelle eine private P2P-Lobby für bis zu vier Spieler und lade Freunde über Steam ein. Alle benötigen dieselbe Mod-Version. Beim Raumwechsel sehen alle, wer noch lädt.

## Español (Latinoamérica)

Crea una sala P2P privada para hasta cuatro jugadores e invita a tus amigos por Steam. Todos necesitan la misma versión del mod. Al entrar en cada sala, el grupo ve quién sigue cargando.

## Français

Créez un salon P2P privé pour quatre joueurs maximum et invitez vos amis via Steam. Utilisez tous la même version du mod. À chaque changement de salle, tout le groupe voit qui est encore en chargement.

## Italiano

Crea una lobby P2P privata per un massimo di quattro giocatori e invita gli amici tramite Steam. Tutti devono usare la stessa versione della mod. Entrando in una stanza, il gruppo vede chi sta ancora caricando.

## 日本語

最大4人の非公開P2Pロビーを作り、Steamでフレンドを招待できます。全員が同じバージョンのMODを使用してください。部屋に入る際、誰がまだロード中か全員に表示されます。

## 한국어

최대 4명의 비공개 P2P 로비를 만들고 Steam에서 친구를 초대하세요. 모두 같은 버전의 모드를 사용해야 합니다. 방에 들어갈 때 누가 아직 로딩 중인지 모두에게 표시됩니다.

## Polski

Utwórz prywatne lobby P2P dla maksymalnie czterech graczy i zaproś znajomych przez Steam. Wszyscy potrzebują tej samej wersji moda. Przy wejściu do pomieszczenia każdy widzi, kto jeszcze się ładuje.

## Português (Brasil)

Crie uma sala P2P privada para até quatro jogadores e convide amigos pela Steam. Todos precisam usar a mesma versão do mod. Ao entrar em cada sala, o grupo pode ver quem ainda está carregando.

## Türkçe

En fazla dört oyuncu için özel bir P2P lobisi oluşturup arkadaşlarını Steam üzerinden davet et. Herkes modun aynı sürümünü kullanmalı. Odaya girerken kimlerin hâlâ yükleme ekranında olduğunu herkes görebilir.

## 简体中文

创建最多 4 人的私人 P2P 大厅，通过 Steam 邀请好友。所有玩家都需要安装相同版本的模组。进入房间时，大家都能看到谁还在加载。

## 繁體中文

建立最多 4 人的私人 P2P 大廳，透過 Steam 邀請好友。所有玩家都需要安裝相同版本的模組。進入房間時，大家都能看到誰還在載入。

## Демонстрация / Gameplay

![Кнопка создания P2P-лобби / Create P2P Lobby button](images/coop-menu.png)

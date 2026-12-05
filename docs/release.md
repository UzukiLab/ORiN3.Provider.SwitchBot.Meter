# ビルドの自動化とリリース手順

GitHub Actions で、テストと nuget.org への公開を自動化しています。

| ワークフロー | いつ動くか | やること |
|---|---|---|
| [CI](../.github/workflows/ci.yml) | main への push、Pull Request、手動実行 | ビルド、パッケージ作成、テスト。テスト結果と .nupkg を成果物として保存 |
| [Release](../.github/workflows/release.yml) | Actions 画面からの手動実行（main）、または `v` で始まるタグの push（例: `v1.0.0-beta.2`） | バージョンとタグの確認、ビルド、テスト、nuget.org への公開、GitHub Release（とタグ）の作成 |

Bluetooth の実機を使う確認（`tools/ProviderSmokeTest`、`tools/BleProbe`）は CI では動かしません。リリース前に手元の PC で行います。

## 最初に一度だけ行う設定

### 1. GitHub の Environment

リポジトリの Settings → Environments → New environment で `nuget` を作り、Required reviewers に自分を追加します。
これで、Release ワークフローは承認ボタンを押すまで nuget.org に公開しません。

- GitHub Free / Pro / Team では、Required reviewers は**公開リポジトリでのみ**使えます。非公開のあいだは承認を挟めないため、リポジトリを公開してから設定してください。

### 2. nuget.org の Trusted Publishing

nuget.org にサインインし、ユーザーメニューの Trusted Publishing でポリシーを作ります。API キーは使いません。

| 項目 | 値 |
|---|---|
| Repository Owner | `azemichi-labs` |
| Repository | `ORiN3.Provider.SwitchBot.Meter` |
| Workflow File | `release.yml` |
| Environment | `nuget` |

- 非公開リポジトリで作ると、ポリシーは 7 日間の仮有効になることがあります。7 日以内に一度公開すると正式に有効になります（期限が切れても画面から延長できます）。
- まだ nuget.org に無いパッケージ名を、このポリシーで最初から公開できるかは未確認です。最初の版は手動でアップロードしておくと確実です。

### 3. GitHub の Secret

Settings → Secrets and variables → Actions で、`NUGET_USER` に nuget.org のユーザー名（`HirotaTouma`）を登録します。メールアドレスや API キーではありません。

## リリースの手順

1. バージョンを上げる。次の場所をそろえます。
   - `Directory.Build.props` の `<Version>`
   - `src/Azemichi.ORiN3.Provider.SwitchBot.Meter/.orin3providerconfig` の `"version"`
   - `src/Azemichi.ORiN3.Provider.SwitchBot.Meter/build_manual.py` の `VERSION` と `RELEASES`（改訂履歴）
   - README（日本語・英語）、テスト、`tools/ProviderSmokeTest/SmokeOptions.cs` の既定値
2. マニュアルを作り直す: `python3 src/Azemichi.ORiN3.Provider.SwitchBot.Meter/build_manual.py`
3. 手元でビルド・テストし、実機でスモークテストを行う。
4. main に push し、CI が成功することを確認する。
5. Release ワークフローを始める。次のどちらかです。
   - **手動実行**: GitHub の Actions → Release → Run workflow で、ブランチ `main` を選んで実行する。タグ `v<Version>` は GitHub Release と一緒に自動で作られます（同じタグがすでにあると止まります）。
   - **タグの push**:

     ```
     git tag v1.0.0-beta.2
     git push origin v1.0.0-beta.2
     ```

6. GitHub の Actions で Release ワークフローを開き、`publish` ジョブを承認する（Review deployments）。
7. nuget.org で公開を確認する。GitHub Release も自動で作られ、.nupkg が添付されます（`-beta` などが付く版はプレリリース扱い）。

タグとバージョンが一致しないときは、Release ワークフローは公開せずに失敗します。同じバージョンがすでに nuget.org にあるときは、アップロードを飛ばします（`--skip-duplicate`）。

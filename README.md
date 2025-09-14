CDDL → C# Generator (CBOR)

概要:
- CDDL を読み取り、対応する C# クラスを生成します。
- 生成コードは System.Formats.Cbor を用いて CBOR のシリアライズ/デシリアライズが可能です。
- 生成コードは .NET Standard 2.0 互換を目標にしており、古めの .NET（.NET Framework 4.6.1+ など）でも利用可能です。
- ビルド時自動生成（MSBuild ターゲット）に対応。

制約/スコープ（初期実装）:
- 対応する CDDL のサブセット: `type = { ... }`（テキストキーのマップ）
  - フィールドの optional 指定（`? field: type`）対応
  - 基本型: `int`, `uint`, `nint`, `tstr`, `bstr`, `bool`, `float`
  - ネストしたユーザー定義マップ型
- 配列/タグ/代替（choice）などは未対応（今後拡張可能）

生成コードのAPI:
- 各生成クラスは以下のメソッドを持ちます。
  - `public static T FromCbor(byte[] data)`
  - `public static T FromCbor(System.ReadOnlyMemory<byte> data)`
  - `public byte[] ToCbor()`

  内部的に `System.Formats.Cbor.CborReader/CborWriter` を用います。

使い方（MSBuild 統合）:
1) プロジェクトに NuGet 参照を追加してください（生成コードの実行に必要）。

   <ItemGroup>
     <PackageReference Include="System.Formats.Cbor" Version="7.0.0" />
     <PackageReference Include="System.Memory" Version="4.5.5" />
   </ItemGroup>

   備考: System.Formats.Cbor は .NET Standard 2.0 対応版を選定しています。環境に合わせてバージョン調整してください。

2) 本リポジトリの `build/CddlCodeGen.targets` をプロジェクトにインポートします。

   例: `<Project Sdk="Microsoft.NET.Sdk">` の直下あるいは末尾に追加

   <Import Project="../build/CddlCodeGen.targets" />

   パスはプロジェクトからの相対パスに調整してください。

3) CDDL ファイルをプロジェクト配下に配置します（既定では `**/*.cddl` を検出）。

4) ビルドすると `obj/generated-cddl/` に .cs ファイルが生成され、同一ビルド内でコンパイル対象に組み込まれます。

カスタマイズ可能な MSBuild プロパティ/Item:
- `CddlNamespace` 生成先の名前空間（既定: `$(RootNamespace)`）
- `CddlGenOutputDir` 出力ディレクトリ（既定: `$(MSBuildProjectExtensionsPath)generated-cddl` → 通常は `obj/generated-cddl`）
- `CddlGeneratorProject` ジェネレータの .csproj へのパス
- `Cddl` 入力 CDDL の Item（既定は `**/*.cddl` 自動検出）

例: 最小 CDDL

  person = {
    name: tstr,
    age: int,
    ? nickname: tstr
  }

これにより `Person` クラスが生成され、

  var p = Person.FromCbor(bytes);
  var bytes = p.ToCbor();

のように利用できます。

開発メモ:
- ジェネレータは `src/CddlCSharpGenerator` にあり、`dotnet run --project src/CddlCSharpGenerator -- <cddl files> -o <outDir> - n <namespace>` でも単体実行できます。
- このリポジトリでは実行は行いません（CI/環境依存のため）。ローカルで実行してください。

ソリューション構成:
- ルートに `cddl-csharp-generator.sln` を追加しています。
- プロジェクト:
  - `src/CddlCSharpGenerator`（コード生成ツール / .NET 8）
  - `samples/SampleNet461App`（生成コード利用サンプル / net461）

ビルド手順（ソリューション）:
- `dotnet build cddl-csharp-generator.sln` で一括ビルドできます。
- サンプル実行: `samples/SampleNet461App/bin/Debug/net461/SampleNet461App.exe`

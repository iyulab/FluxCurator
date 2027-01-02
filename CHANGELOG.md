# Changelog

All notable changes to this project are documented in this file. Versions follow
[Semantic Versioning](https://semver.org/); while the major version is 0, a minor release may contain
breaking changes, and each one is marked **Breaking** with a migration note.

## [Unreleased]

### Fixed
- **A long Korean text without spaces is chunked in time that grows with its length.** Twice the text took four times as long: a million syllables without
  a space or a sentence end, as an extraction that lost its spaces gives, took most of a minute and now takes well under a second. Chunks are the same as before.

## [0.31.0] - 2027-01-02

### Fixed
- **Breaking by observation: two numbers side by side are no longer masked as one.** In `1000  2157 18067894` the last two columns were read as a
  twelve-digit national ID whenever the check digit happened to fit. A My Number, Aadhaar, SSN, SIN, TFN, CPF or card number that has separators is now
  recognized only when they stand where the number is written with them (`1234 5678 9012`), or when a word names it on the same line
  (`My Number 1234 56789012`). Migration: none for numbers in their written form or without separators; they are masked as before.

## [0.30.0] - 2027-01-01

### Fixed
- **Breaking by observation: sentence ends are found where they were missed, so a text gives other chunks than before.** Migration: index documents
  again to get them; nothing else changes. Of the sentence ends inside a line that people marked in 30 biomedical papers, English finds 97.5%
  instead of 62.5%, and 98.5% of the ends it finds are right instead of 95.2%.
  - English: an end is seen after a closing bracket, quote or sign (`(Figure 1). We`, `"stop." We`, `20%. We`), after `…`, and before a number, an opening
    bracket, a name such as `p53` or a part such as `(a)`.
  - English, Spanish, French, German, Portuguese, Russian and Vietnamese: an initial (`S. Lindtner`) ends no sentence, unless a word such as "The" follows
    (`vitamin C. The`). Abbreviations of two words (`et al.`) and those after a bracket or a line break are recognized, and the lists are longer.
  - The closing quote or bracket after the mark stays with its sentence, also in Chinese and Japanese; it began the next one. A sentence that goes on after
    it (`"Halt!" - rief er`) is not cut. A German ordinal (`am 3. Mai`) ends no sentence.
- `ChunkMetadata.StartsAtSentenceBoundary` is documented as what it is: it describes the chunk without its overlap, while `Content` begins with the overlap.

## [0.29.0] - 2027-01-01

### Fixed
- **Breaking by observation: chunks are cut at better places, so a text gives other chunks than before.** Migration: index documents again to get them;
  nothing else changes.
  - The number of a list item (`1. `, `a. `, `가. `) no longer ends a sentence. A chunk could end with the bare number and the next one start without it:
    one in ten chunks of numbered Korean prose did.
  - In a Korean text a quote or parenthesis without its partner no longer hides every sentence end after it. It counts only when its partner follows in
    the same paragraph within 1,000 characters; `'26` and `5"` are no quotes.
  - The `Token` strategy ends a chunk at a word where no sentence ends near the target. With the default `PreserveSentences` it cut inside the word.
  - Splitting a chunk that is too long gives pieces of about `TargetChunkSize`; they came out smaller, because a growing piece was counted again and again.

## [0.28.0] - 2027-01-01

### Changed
- **Breaking: a profile derived from `LanguageProfileBase` overrides `FindSentenceBoundaries(text, cancellationToken)`.** The overload without a token calls it.
  Migration: add the parameter to the override. `ILanguageProfile` has the new overload with a default, so a profile of your own that implements it compiles as before.

### Fixed
- **A long Korean text is chunked in seconds, not hours.** For every sentence end the quotes and parentheses were counted from the start of the text again:
  a million characters took 42 seconds and 27 million would have taken hours; 27 million now take 7. The chunks are the same.
- **The `Token` strategy, which `Auto` picks for a text without sentence ends or blank lines (records, logs), no longer goes over the whole text for every
  chunk.** 27 million characters take 5 seconds; a million took more than four. The chunks are the same.
- **A cancelled `ChunkAsync` ends within a fraction of a second on such texts**, in every strategy and in balancing; finding sentences and splitting a long
  paragraph or section did not look at the token.
- The `Token` strategy with `PreserveSentences = false` no longer runs forever on a word followed by a run without spaces longer than a chunk.

## [0.27.0] - 2026-12-29

### Changed
- **Breaking: a chunker derived from `ChunkerBase` overrides `SplitAsync`, not `ChunkAsync`.** `ChunkAsync` now adds the line numbers to what `SplitAsync` returns.
  Migration: rename the override, make it `protected`, and drop the default value of its token.

### Fixed
- **Breaking (observed output): `Location.StartLine` and `EndLine` are lines of the source text.** They were counted in the chunk's own text, so chunks after the
  first carried a line number unrelated to where they are, and table chunks and pieces split by balancing always said line 1. This holds for every strategy.
- **Breaking (observed output): `Location.StartPosition` and `EndPosition` are where the chunk's text is.** A trimmed chunk no longer counts the whitespace around it.
  In a section that `Hierarchical` splits, chunks after the first were off by the blank lines under the header (by the whole header with `PreserveSectionHeaders = false`);
  a piece that balancing splits from a chunk with an overlap was off by the length of the overlap.
- **Breaking (observed output): balancing joins small chunks with what stands between them in the text**: a space, a line break or a blank line. It always wrote a
  blank line, also in the middle of a sentence. The overlap of a joined chunk no longer stands in the text twice, the location covers every joined chunk and not only
  the first, and a small chunk is not joined with the one before it when the two are larger than `MaxChunkSize`.
- `Metadata.OverlapFromPrevious` is the text the chunk begins with. It could carry whitespace at its start that the trimmed content does not have, and a piece split by
  balancing lost it.

## [0.26.0] - 2026-12-28

### Fixed
- **A Korean phone number with its first part in parentheses is masked whole: `(010) 1234-5678`, `(070) 1234-5678`, `02)123-4567`, `031) 123-4567`.**
  Only `(02) 555-1234` and other area codes in both parentheses were found; the others were left in the text, or lost only their last eight digits.
- **Breaking (observed output): a company's registration number (`법인등록번호 131111-2553046`) and a barcode (`바코드 8801236608942`) are no longer masked as a
  resident number** when that name stands directly before them. Without the name the two cannot be told apart, and the number is still masked.

## [0.25.0] - 2026-12-27

### Added
- `PIIMatch.NationalIdType` names the national ID a match is (`RRN`, `SSN`, `My Number`, …); null for other types.
- `PIIDetectorBase.ValidateMatch(text, index, value, out confidence)`: a detector can judge a value by the text around it.

### Changed
- **Breaking: `MaskingStrategy.Hash` needs `PIIMaskingOptions.HashKey`** (a secret of at least 16 bytes) and writes 128 bits of HMAC-SHA256. It was the first 32 bits of a SHA-256 without a key, which can be undone for a phone or ID number by hashing every possible one. Without a key `PIIMasker` throws `ArgumentException`. Migration: set `HashKey`; hashes written before do not match the new ones, and should be treated as readable.

### Fixed
- **Breaking (observed output): an order, lot or amount of 9, 11, 12 or 15 digits is no longer masked as a national ID because of its length.** Under the default options every 11- and 12-digit number and 89 % of 9-digit numbers were. A US SSN, My Number, CPF, Steuer-ID, Personalausweis, INSEE or DNI number whose check digit does not hold (an SSN has none) is now reported only in its written form (`234-56-7890`) or after a word that names it on the same line (`SSN 234567890`). About one bare 9- or 12-digit number in five still has the check digit of some country; set `LanguageCodes` to the countries you expect. Migration: a column of bare SSNs under a header line is no longer found - mask it by its name, or register a detector.
- **Breaking (observed output): a Korean resident number issued since October 2020 is found with `MinConfidence` above 0.85.** Its last digits are random, so nine in ten failed the old checksum and scored 0.85. A number with the hyphen, after `주민등록번호` / `주민번호`, or with a birth date since then scores 0.95 or more.
- **Breaking (observed output): `MaskingStrategy.Partial` hides a national ID whole**, except the birth date of a Korean number. It left the first six characters of every country's number: six of the nine digits of an SSN.
- **Breaking (observed output): `Partial` hides a credential whole, and an e-mail address with a short name or domain is no longer returned as written** (`ab@cd.kr` is `a*@c*.kr`). `MaskCharacter` applies to every type.
- **Breaking (observed output): a text the strategy returned as one chunk is split when it is larger than `MaxChunkSize`.** Balancing ran only on two or more chunks, so a list or a log without sentence ends came back whole, however long. `EnableChunkBalancing = false` keeps the strategy's own chunks.
- **Breaking (observed output): an oversized chunk without sentence ends is split between lines, or between words, not inside a word.** A surrogate pair is never cut.
- **Breaking (observed output): a chunk repeats about `OverlapSize` tokens of the one before it, not a whole code block, log or list.** The overlap went back to the start of a sentence, however far: a text without sentence ends came out twice. Past twice `OverlapSize` it now starts at a line, or at a word. An overlap no longer starts inside a fenced block that ends in it, so the text after a block is not read as code.

## [0.24.0] - 2026-12-24

### Fixed
- **Breaking (observed output): a value right after an escape sequence of a JSON string is masked.** In a log line serialized as JSON, `"one\n203.0.113.45"` kept the address, because the `n` of `\n` was read as part of the token; every detector was affected. It holds for `\n`, `\r`, `\t`, `\b`, `\f` and `\u003c`, and the escape itself stays, so the masked line is still JSON.
- **Breaking (observed output): a secret in JSON nested inside a JSON string is masked**: `{\"password\":\"…\"}`, `{\u0022token\u0022:\u0022…\u0022}`, `\"Authorization\":\"Bearer …\"`. The value ends before the escaped quote, which was taken with it before.
- **Breaking (observed output): the fraction of a decimal number is not reported as an identifier or a phone number** (`1642990909.850305080`). A number written in groups after a list number (`1.010-1234-5678`) still is.
- **Breaking (observed output): `pwd` with an absolute path is a working directory, not a credential** (`"pwd":"/var/www/html"`, `PWD=/home/deploy`, `pwd=C:\work`). Any other value of `pwd` is masked as before, and so is a path under `password`.

## [0.23.0] - 2026-12-24

### Added
- **Breaking (observed output under `PIIType.All` / `Strict`): Korean business registration numbers are masked as `[TAX_ID]`.** A new `KoreaBusinessNumberDetector` reports `PIIType.TaxId` for `123-45-67891`, and for the same ten digits after a business-number word (`사업자`, `business registration`, `biz_no`, `brn`) on the same line; the check digit must match in both cases. To keep them, leave `TaxId` out of `TypesToMask`.

### Fixed
- **Breaking (observed output): Korean non-geographic phone numbers are masked as phone numbers**: `070-1234-5678`, `080-123-4567`, `0505-123-4567`, with or without separators. 080 numbers were found below the usual `MinConfidence`, 050x numbers were missed, and a bare 070 number was reported as a national ID.

## [0.22.0] - 2026-12-15

### Added
- **Breaking (observed output under `PIIType.All` / `Strict`): secrets in log text are masked: `password=…`, `"api_key": "…"`, `PGPASSWORD=…`, connection-string `Password=…;`, `Authorization: Bearer …` / `X-Api-Key: …` headers and PEM private-key blocks.** A new `CredentialDetector` reports the value only, so the key stays readable (`password=[CREDENTIAL]`). The key has to name a credential (`password`, `pwd`, `secret`, `client_secret`, `api_key`, `access_key_id`, `secret_access_key`, `token`, `auth_token`, `private_key`, …); a bare `key=` and words without a following `=`/`:` (`token refresh`, `password policy`) are left alone, and a placeholder value (`***`, `[CREDENTIAL]`) is not re-masked. `Credential` is in `PIIType.All` (and `Strict`), not in the default `PIIType.Common`.
- **Breaking (observed output under `PIIType.All` / `Strict`): a URL's userinfo secret is masked in two more forms: `scheme://:password@host` (no user name) and the user of an http(s) URL with no password (`https://token@host`, the form a git access token takes).** The host stays; the user name of another scheme (`ssh://git@host`) is not a secret and is left alone.

### Changed
- **Breaking: `PIIType.UrlCredential` is `PIIType.Credential`** (same flag value, same `[CREDENTIAL]` token): it now covers secrets anywhere in the text, not only inside a URL. Migration: replace `UrlCredential` with `Credential`.

### Fixed
- **Breaking (observed output): `https://token@host` is no longer masked as an e-mail address.** The address detector read `token@host` as a mailbox and erased the host (`https://[EMAIL]/org/repo`); the part of a URL authority before `@` is never an address. Under the default `PIIType.Common`, which does not include `Credential`, such a token is therefore no longer masked at all - it had been hidden only by the misclassification. Migration: a masker that must hide URL tokens includes `PIIType.Credential` in `TypesToMask` (`PIIType.All` and `Strict` do).

### Dependencies
- Re-pinned third-party packages: `Microsoft.Extensions.AI.Abstractions` 11.0.0 -> 11.1.0, `Microsoft.Extensions.DependencyInjection.Abstractions` 11.0.0 -> 11.0.1.

## [0.21.0] - 2026-12-01

### Dependencies
- **Breaking: the `Microsoft.Extensions.*` 11 line.** Re-pinned `Microsoft.Extensions.AI.Abstractions` 10.11.0 -> 11.0.0, `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.14 -> 11.0.0. The packages keep their `net10.0` target; on a .NET 10 runtime an app now loads the 11.0 builds of `System.Text.Json`, `System.Diagnostics.DiagnosticSource` and the other packages these depend on, app-local over the runtime's own. Migration: a consumer that pins any of these at 10.x directly gets NU1605 on restore - move those pins to 11.0.0 in the same change.

## [0.20.0] - 2026-11-16

### Added
- **`MarkdownFences` (`FluxCurator.Core.Infrastructure.Refining`): the fenced-code-block scan, public.** `FindRanges`, `Contains`, `LineMask` and `Shield` / `Shielded(text, step)` - runs a text-level step of your own over a Markdown text with each fenced block (backtick or tilde, a longer fence closed only by an equal or longer one, an unclosed fence to the end, a fence in a list item) hidden behind one placeholder line and put back exactly as written; a step that loses the placeholder is skipped for that text instead of losing code. Only a closed fence is hidden (an unclosed one is left to the step), a bare line of four or more tildes is a separator and not a fence, a closing fence indented more than three columns deeper than its opening is code, the placeholder is not markup (a `<!--.*?-->` pattern leaves it) and a block always comes back on lines of its own even when a whitespace preset glued the placeholder to the prose around it; `FenceShield` maps offsets and line numbers of the shielded text back to the original.
- **`FenceShield` can hide code from a language model: `ModelText`, `RestoreModelAnswer(answer)`, `UnsafeToSend`.** A model does not see the private-use characters of the placeholder (measured with a local model: it answered every one as a backtick fence), so `ModelText` shows each block as a plain marker line instead; `RestoreModelAnswer` puts the blocks back and returns null unless the answer carries every marker exactly once, in order and on a line of its own and the code of the restored text is the code that was hidden (a marker the model dropped, repeated, moved, wrapped in backticks or set in a sentence, or a fence it added, is refused - keep the text you sent). `RestoreModelAnswer` refuses (null) every answer for a text that is `UnsafeToSend`. `UnsafeToSend` is true when the text holds fenced code and already holds the placeholder delimiters or a marker-looking line of its own, so the markers could not be told from the text: do not send such a text. The marker spelling is not a contract. Scan facts moved here from a consumer that kept a second copy of the scan.

### Fixed
- **Breaking by observation: a paragraph chunk that carries an overlap no longer fuses the overlap with its own first line.** With `OverlapSize > 0` and `TrimWhitespace` (the default of FileFlux) the previous chunk was trimmed before its tail was taken as the overlap, so the line break between the overlap and the next paragraph was lost: `...about beta.` + `<!-- CODE_START -->` came out as `...about beta.<!-- CODE_START -->`, and a marker line followed by a code fence came out as `<!-- CODE_START -->```xml` (the fence line was no fence any more). On a 30-section test document the old text fused 55 lines in 29 chunks. The overlap now carries the whitespace that separated the previous chunk from the next text, unless the next text already starts with a line break of its own (an indented fence starts with spaces only, and keeps the break); `OverlapFromPrevious` still holds the overlap text without that break. The Sentence, Hierarchical and Token chunkers were measured and do not fuse. Chunk text of stored documents that were chunked with an overlap changes at the seam (re-chunk to get the unfused text).
- **`TextRefiner.Refine` (and `Curator.RefineText` / `WithTextRefinement`) leaves a Markdown fenced code block exactly as written, with every preset.** The refiner tidies prose, and applied its steps inside code too: lines lost their indentation, a line that repeats (`}` `}` `}`) was collapsed to one, blank-line runs were cut, trailing spaces were stripped, `RemovePatterns` / `ReplacePatterns` rewrote code. Fenced blocks are now hidden from every step (`MarkdownFences.Shielded`). **Observable:** a custom pattern no longer matches inside a fenced block; text without a fence is refined as before.

### Dependencies

- Re-pinned third-party packages: 1 .NET servicing pins (Microsoft.Extensions) 10.0.13 -> 10.0.14 (the 10.0.14 security servicing release).

## [0.19.0] - 2026-10-26

### Changed
- **Breaking: token estimates — and so chunk sizes — are charged per kind of character.** Every built-in
  `ILanguageProfile.EstimateTokenCount` charges each kind of character (Latin letters, Hangul, kana, Han, digits,
  punctuation, whitespace runs, other scripts) at ratios fitted to the o200k_base tokenizer — the estimator IndexThinking,
  FluxIndex and MemoryIndexer use — instead of one characters-per-token figure per language. The German, Spanish,
  Vietnamese, Thai and Russian profiles charge their own letters at a ratio fitted to that language. Estimate / o200k over a
  set of texts, before → after: English chat 1.21 → 1.02, Korean passages 0.74 → 1.00, mixed Korean/English notes
  0.68 → 0.98, JSON 0.72 → 0.97, Chinese 0.77 → 0.91; the five fitted languages are within a few percent of 1.00 (fitted on
  the same sample). Chunkers that size by `MaxChunkSize` tokens therefore cut English into larger chunks and Korean, mixed
  text and JSON into smaller ones. `LanguageProfileBase.CharsPerToken` is removed. Migration: a custom profile that
  overrode `CharsPerToken` overrides `EstimateTokenCount` instead.

## [0.18.1] - 2026-10-20

### Fixed
- **The seconds of a time of day are no longer masked as a phone number.** With seven fractional digits (the .NET
  round-trip `"O"` format, e.g. `2026-10-20T10:24:03.5968830+00:00`, or a `TimeSpan` such as `00:00:02.5551234`) the
  phone detector read `03.5968830` as a Korean landline and masked the timestamp's seconds. Numeric detectors now treat
  a digit run joined by a colon to another digit as a group of a longer number, the same way they already treated
  hyphens: a match does not start right after `<digit>:` or end right before `:<digit>`. A phone after a label colon
  (`Tel:010-1234-5678`) or after a space-separated time is still reported.

## [0.18.0] - 2026-10-19

### Changed
- **Breaking: the Korean preset masks passport and driver's license numbers too.** `PIIMaskingOptions.ForLanguage("ko")`
  (and `ForLanguages(...)` with `ko`, any region tag such as `ko-KR`) now masks `Common` plus `Passport | DriversLicense` —
  the unique identifiers of the Personal Information Protection Act, Art. 24, the same set FluxGuard acts on by default.
  Other presets and the `Common` default are unchanged. Migration: to keep the previous set,
  `options.TypesToMask &= ~(PIIType.Passport | PIIType.DriversLicense)`.

### Added
- **Korean driver's license numbers are detected and masked** (`PIIType.DriversLicense`, new `DriversLicenseDetector`,
  registered by default): the written form `11-22-123456-78` on its own, and its twelve digits after a license word
  (`운전면허`, `driver's license`, `driving licence`, `免許`). The type was declared with no built-in detector;
  `PIIMasker.CoveredTypes` now includes it whenever `TypesToMask` does (`PIIType.All` / `PIIMaskingOptions.Strict`) —
  the default `PIIType.Common` is unchanged.

### Dependencies
- .NET runtime packages 10.0.12 -> 10.0.13 (the 10.0 servicing band; `Microsoft.Extensions.*` and their siblings move together).

## [0.17.0] - 2026-10-16

### Added
- **`FluxCurator.Core` is declared trimming- and Native-AOT-compatible (`IsAotCompatible`).** PII masking, detection,
  chunking and refinement run in a trimmed or Native AOT executable without warnings; CI publishes a small Native AOT
  executable that masks a line and runs it.
- **`PIIDetectorBase.CreateRegex()`** — a detector can return a source-generated regex (`[GeneratedRegex]`) instead of the
  one constructed from `Pattern` at run time. Every built-in detector now does, so their matchers stay compiled under
  Native AOT (where `RegexOptions.Compiled` falls back to the interpreter) and cost nothing to construct.

### Fixed
- **Korean sentence and section detection no longer compiles its regexes on every call.** `KoreanLanguageProfile`
  built a `RegexOptions.Compiled` regex per `FindSentenceBoundaries` / `FindSectionHeaders` call, and every profile did
  the same for paragraph boundaries; they now use the profile's cached regex or a source-generated one.

## [0.16.0] - 2026-10-16

### Changed
- **Breaking: `EmbeddingGeneratorEmbedder` reads its dimension when it is used, not at construction.** A generator that
  reports no `EmbeddingGeneratorMetadata.DefaultModelDimensions` (with no `dimensions` argument), or one that contradicts
  the argument, now fails with `InvalidOperationException` on `EmbeddingDimension` or the first embed instead of
  `ArgumentException` from the constructor. A container that registers the embedder for every host (FileFlux does) no
  longer breaks hosts that never chunk semantically. A non-positive `dimensions` is still refused at construction.
  Migration: catch `InvalidOperationException` at use where you caught the constructor's `ArgumentException`.

## [0.15.0] - 2026-10-15

### Added
- **Semantic chunking runs on any `Microsoft.Extensions.AI` embedding generator.** `new Curator().UseEmbeddingGenerator(generator)`
  or `services.AddEmbeddingGeneratorEmbedder()` (before `AddFluxCurator()`) — OpenAI, Azure OpenAI, Ollama, LMSupply,
  IronHive — with no `IEmbedder` to write (`EmbeddingGeneratorEmbedder`). The dimension is the generator's or the one
  passed; batches are one generator call, and a short result or a vector of another size throws. `FluxCurator` now
  references `Microsoft.Extensions.AI.Abstractions`.

### Documentation
- **`PIIMaskingOptions.MaskCharacter` says what it changes:** the character `Partial` masking uses. The XML doc had said
  «for asterisk masking», but `Asterisk` always uses `*` and `Character` always uses `X`. Behaviour is unchanged.

### Changed
- **The packages from this repository depend on each other at exactly the same version** (`[x.y.z]`), not a floor.
  A consumer that moves one of them while a family member it depends on resolves at an older version now gets restore warning NU1608 naming
  the pair (an error where warnings are errors) — before, the mixed versions restored silently and could fail at run time.
  A member that reaches you only through another package's floor is not covered: pin every member you load and move them together.
- **The nuget.org «Release Notes» of every package link to the GitHub release of its version**, whose notes are this CHANGELOG's section for that version.

## [0.14.0] - 2026-10-07

### Added
- **Bank account numbers, passport numbers, URL credentials and MAC addresses are masked.** Built-in detectors now
  report `BankAccount` (an IBAN by its check digits; a 10-16 digit number such as `110-234-567890` after an account word
  like `account` or `계좌` on the same line), `Passport` (`M12345678`, `M123A4567` or nine digits after a passport word)
  and `UrlCredential` (the value of a credential-named URL parameter such as `token` or `api_key`, and the password of
  `scheme://user:password@host` - only the secret is masked, the URL stays readable), and the new
  `PIIType.HardwareAddress` (`00:1A:2B:3C:4D:5E`, `00-1A-…`, `001a.2b3c.4d5e`; token `[MAC]`). Before, `TypesToMask = All`
  left all four in the text.
- **`PIIMasker.CoveredTypes`: the types a masker can actually find** with its options and registered detectors. `All`
  also names categories only a registered detector reports (`PersonName`, `Address`, `DriversLicense`, `TaxId`,
  `SocialSecurityNumber`); their documentation now says so.

- **Values of machine-identifier keys are not masked.** `PIIMaskingOptions.NonPiiKeys` (default
  `DefaultNonPiiKeys`: audit ids `uid`/`auid`/`ses`, `pid`/`tid`, ports, sizes, sequence numbers, timestamps, journald
  fields, ...) names keys whose `key=value`, `key: value` or `"key": value` is never PII, whatever its shape; a segment of a
  compound identifier such as a journald cursor (`...;m=0161431588;t=...`, `;`-separated `k=v` segments, two or more of the others hex ids of 8+ characters)
  is not reported either. Before, `uid=0161431588` and the cursor's `m=` field were masked as phone numbers, breaking
  the identifier. The same number under another key is still masked; add keys or clear the set to change it.

### Changed
- **Breaking**: `PIIType.URL` is `PIIType.UrlCredential` (same flag value), token `[CREDENTIAL]` instead of `[URL]` - the
  type masks a URL's secret, not the URL. Migration: rename references; a custom token keyed on `URL` keys on
  `UrlCredential`.

### Fixed
- **A ten-character hostname is no longer masked as a German ID card number.** The Personalausweis pattern matched any
  letter followed by nine letters or digits, case-insensitively, and never computed the check digit it described
  (`Pitsdshdb1` -> `[NATIONAL_ID]`). It now takes upper case and the card's alphabet only (digits and consonants without
  vowels) and checks the 7-3-1 check digit (valid 0.95, wrong check digit 0.85).
- **The password@host of a URL is no longer read as an email address**, so `postgres://app:secret@db.internal` masks the
  password instead of leaving it behind a low-confidence email match.

## [0.13.0] - 2026-10-07

### Changed
- **A table's caption names its chunks even when notes sit between them.** A caption-shaped line within 8 non-blank
  lines above a table (`<표 N> …`, `[표 N] …`, `표 N. …` / `표 N-1 …`, `Table N: …`, `Tab. N …`; figure captions are not
  used) takes the first `table_context` slot; the short lines directly above the table fill the rest. Footnote and note
  lines (`3. … 한다.`, `4) …`, `*`, `※`, `주)`, `Note:`, `자료출처:`, `출처:`, `Source:`) are skipped instead of ending the
  look-back. The search stops at a table row, so a caption of the table above is not taken. Without a caption the
  behaviour is unchanged. `table_context` and table chunk text change for such documents — re-chunk to pick it up.

## [0.12.0] - 2026-10-06

### Added
- **A table chunk carries the line(s) that name the table.** The short lines directly above a table (a title, a
  `(단위: …)` / unit line — at most 80 characters, not ending like a sentence), or else the nearest heading, are
  repeated at the top of each of the table's chunks above the header row, so a numbers-only table piece is found by the
  words that name the table. The lines stay in the preceding text chunk as well; the repeated text is in the chunk's
  `table_context` metadata. `ChunkOptions.TableContextLines` (default 2; 0 turns it off). Table chunk text changes for
  documents with such lines — re-chunk to pick it up.

## [0.11.0] - 2026-10-06

### Changed
- **Tables stay whole in every chunking strategy.** A Markdown pipe table becomes its own chunk when it fits
  `MaxChunkSize`; a larger one is split only between rows, with its header and delimiter rows repeated at the top of
  every piece, so a chunk holding table rows always names its columns and no chunk or overlap starts inside a row.
  Table chunks carry `Metadata.Custom` `table`, `table_index` (which table of the input), `table_piece`/`table_pieces`
  and `table_row_start`/`table_row_end`.
  Applies to the built-in strategies from `ChunkerFactory` (a chunker you register yourself is returned as is);
  `ChunkOptions.PreserveTables = false` restores the previous behaviour. `TableAwareChunker` wraps any `IChunker`.

## [0.10.4] - 2026-10-02

### Fixed
- **Packages now carry the license text.** Each `.nupkg` includes `LICENSE` next to the `MIT` expression,
  so an application that ships third-party notices can copy the copyright line from the package.

## [0.10.3] - 2026-10-01

### Changed
- Re-pinned sibling package(s) `Flux.Abstractions` 0.26.0 -> 0.27.0. No source changes.

## [0.10.2] - 2026-09-30

### Fixed
- **An IPv6 address after a label that ends in a hex letter is detected.** `id:2001:db8::1` and `addr:fe80::1` were
  missed because the letter before the colon was read as the end of a longer address. An address inside a longer hex
  run (`deadbeef:2001:db8::1`) is still not reported.
- The email detector no longer lists Korean second-level domains it could never compare; `co.kr`-style domains keep
  the same confidence through their `kr` suffix.

### Changed
- **Documentation describes behaviour only.** The README's architecture diagram shows a generic application layer.

## [0.10.1] - 2026-09-30

### Fixed
- **PII detectors no longer mask part of a longer number or identifier.** Patterns had no boundaries, so a slice of
  a longer run was reported: a 13-digit timestamp, order number or amount as a 12-digit national ID, a hex trace ID
  or hash as a German ID, a UUID as a phone number or (its last group) a 12-digit ID. Every built-in detector now
  matches whole values only - not inside a run of ASCII letters or digits, and a numeric ID not as one group of a
  longer hyphenated number (IPv4 and IPv6 likewise not inside a longer dotted or colon-separated run). A value glued
  to text in a script without spaces, such as `연락처010-1234-5678로`, is still detected; IPv4 addresses in that
  position were previously missed and now match too.
- **Bare runs of digits are no longer masked as phone numbers.** The US format accepted `9876543210`, and the Korean
  service-number format `15000000` or `16777216`, with no separators, so counts, sizes and amounts were masked. US
  numbers now need separators or a parenthesised area code (`234-567-8900`, `(234) 567-8900`) and service numbers a
  separator (`1588-1234`); unseparated Korean mobile and landline numbers (`01012345678`) still match.
- **Phone numbers with a parenthesised area code are detected.** `(02) 555-1234`, `(031) 123-4567` and
  `(051)1234-5678` were not matched at all.
- **Email addresses with non-ASCII characters are detected.** Local parts and domains in any script (`홍길동@회사.kr`,
  `user@회사.한국`, `müller@example.de`) were not matched. A particle written directly after an ASCII top-level
  domain (`홍길동@회사.kr로`) is not taken into the address.
- **`ContainsPII` on a detector no longer stops at the first candidate.** When the first pattern match failed
  validation, `PIIDetectorBase.ContainsPII` returned `false` even if a later match in the same text was valid.

- **`PIIMasker.ContainsPII` answers what `Mask` would mask.** It asked each detector directly, so it ignored
  `MinConfidence` and overlap resolution and could report PII in a text that `Mask` returned unchanged.
- **The README no longer lists `BankAccount` and `URL` as detected.** No built-in detector reports either type; the
  enum values remain for custom detectors.

Custom detectors deriving from `PIIDetectorBase` are unaffected; they can opt into the same matching with the new
protected `TokenStart`/`TokenEnd` and `NumberStart`/`NumberEnd` constants.

## [0.10.0] - 2026-09-30

### Changed
- **Breaking: the entry-point class `FluxCurator` is now `Curator`.** The class shared its name with its namespace, so
  `new FluxCurator()` after `using FluxCurator;` did not compile (CS0118) and callers had to write
  `global::FluxCurator.FluxCurator`. `IFluxCurator`, `Create()` and every method are unchanged.
  Migration: replace `FluxCurator.FluxCurator` / `new FluxCurator()` with `Curator` / `new Curator()`.

### Fixed
- **A registered PII detector now masks.** `PIIMasker.RegisterDetector` and `Curator.RegisterPIIDetector` added the
  detector under its `PIIType`, and `TypesToMask` then filtered it out: a custom detector reports `PIIType.Custom`,
  which no preset includes (not even `PIIType.All`), so it never ran and nothing reported it. A registered detector
  now always runs; `TypesToMask` selects among the built-in detectors only.
- **`WithPIIMasking(...)` after `RegisterPIIDetector` keeps the detector.** Reconfiguring the options rebuilt the
  masker without the detectors registered on the curator.
- **A language tag with a region uses its language's profile.** `ChunkOptions.LanguageCode = "zh-TW"` (or `"pt-BR"`,
  `"en-US"`) matched no profile and fell back to English sentence and token rules without a word; it now resolves to
  the `zh` (`pt`, `en`) profile. Unknown languages still fall back to English.
- **The README's code compiles.** Every C# block is compiled against the current API in CI. The fixes: the entry point
  (above), the three `using` lines the examples need (stated once in Quick Start), a sample SSN the detector treats as
  a known test number, custom detector examples whose type declarations followed their statements, a custom national
  ID example for a country the library already covers, and a FileFlux example naming types from another package.
- **The guides under `docs/` match the API and are compiled in CI too.** Among the corrections: `DocumentChunk.ChunkIndex`
  (not `Index`), `PIIMaskingResult.Matches`, `FilterContent`, `PreprocessingResult`, the services `AddFluxCurator`
  actually registers (`IChunkerFactory` singleton, `IFluxCurator` transient — no separate PII or filter services), how
  `Auto` really selects a strategy (Sentence, Paragraph or Token — never Semantic or Hierarchical, and a
  `ChunkerFactory` cannot resolve it), the removed `IncludeMetadata` option, and the FileFlux integration page, which
  described a strategy type FileFlux does not have.

## [0.9.1] - 2026-09-23

### Changed
- Re-pinned sibling package(s) `Flux.Abstractions` 0.25.0 -> 0.26.0 — re-consumption of already-consumed iyulab packages. No source changes.

## [0.9.0] - 2026-09-21

### Fixed
- **A split section no longer carries its header twice.** The header line was baked into a
  section's content when sections were parsed, and then prepended a second time to the first chunk
  of that section - so any section larger than `MaxChunkSize` repeated its own header. The existing
  duplication guard counted sentence markers rather than the header, so it stayed green. The header
  now enters in exactly one place.
- **`ChunkOptions.PreserveSectionHeaders` now decides whether it enters at all.** It was declared,
  documented and read by nothing: the header was carried into the first chunk unconditionally.
  **The default is unchanged** (`true` - carry it). Setting it to `false` leaves the header out of
  the chunk text while `ChunkMetadata.ContainsSectionHeader` is still stamped, so a consumer that
  suppresses the text can still tell which chunk opened a section.

### Removed
- **Breaking: six public options that nothing read.** Each was declared, documented and defaulted
  to a value that suggested it did something. Migration for every item: delete the assignment.
  - **`PIIMaskingOptions.ValidatePatterns`.** Worth reading twice if you set it: checksum
    validation is real and runs on every match - Luhn for cards, ISO 7064, Modulo-97 and a dozen
    national schemes - but detectors take no options object, so the switch had nowhere to land and
    `false` never disabled anything. Detection quality is not configurable here, and removing the
    switch is the honest statement of that.
  - **`PIIMaskingOptions.EnableParallelProcessing` and `.ParallelThreshold`.** There is no
    parallelism in the PII path: masking is a sequential loop that never inspects the text length.
    Batch-level concurrency lives in `BatchProcessor` and is configured there.
  - **`ChunkOptions.IncludeMetadata`, `ContentFilterOptions.IncludeMetadata` and
    `PIIMaskingOptions.IncludeMetadata`.** All three gated data the library always produces - and
    in the chunking case cannot stop producing, since the chunker reads
    `ChunkMetadata.EstimatedTokenCount` itself to merge and split. Neither `PIIMaskingResult` nor
    `ContentFilterResult` has a metadata field for the other two to gate.

## [0.8.3] - 2026-09-17

This file starts at 0.8.3. Changes in earlier releases were not recorded here; the commit history is
the record for them.

# ThermalFill

Накладка для **Thermal Cam 2.5.1** — програми налаштування й прошивки тепловізійних камер.
ThermalFill нічого не змінює у самій Thermal Cam: він натискає ті самі кнопки й заповнює ті самі
поля, що й людина, через Windows UI Automation.

![](https://img.shields.io/badge/Windows-10%20%7C%2011-blue) ![](https://img.shields.io/badge/.NET-Framework%204.x-blueviolet)

## Що вміє

**Параметри.** Сканує всі сторінки й вкладки Thermal Cam і виписує кожне поле з його поточним
значенням. Галочка навпроти поля означає «це поле записати». Поля без галочки не змінюються
взагалі. Набір галочок і значень зберігається як профіль; профілів може бути скільки завгодно.
Гаряча клавіша застосовує активний профіль, навіть коли вікно ThermalFill згорнуте.

**Калібрування.** Lid calibration (із записом Lid data), ShutterCorrection, BackgroundCorrection —
у заданому порядку. Кінець операції визначається не таймером: Thermal Cam блокує групу кнопок,
поки калібрується, і розблоковує, коли закінчив. Текст результату (`Lid calibration success`,
`... failed!`) читається з накладки у вікні Thermal Cam і класифікується як OK / FAIL.

**Прошивка.** Два файли поспіль із перепідключенням камери між ними:
`файл 1 → USB off → Reload → USB on → Reload → Connect → файл 2`.
USB перемикається через `Disable-PnpDevice` / `Enable-PnpDevice` — потрібні права адміністратора.

**Звіт.** Кожна операція пишеться в `ThermalFill-cameras.csv`: час, серійний номер камери, модель,
профіль, операція, результат.


Програма створює поруч із собою:

| файл | що це |
|---|---|
| `ThermalFill.ini` | налаштування і профілі параметрів |
| `ThermalFill-scan.ini` | список полів, знайдених під час сканування |
| `ThermalFill-log.txt` | повний журнал дій |
| `ThermalFill-cameras.csv` | звіт по камерах |


ипт сам знаходить `csc.exe` та складання UI Automation і збирає `ThermalFill.exe`.

## Як воно влаштоване

`src/ThermalFill.cs` — один файл, без зовнішніх залежностей. UI Automation підключається
через reflection (`Assembly.Load("UIAutomationClient")`), тому бінарник посилається тільки на
`mscorlib`, `System`, `System.Drawing` і `System.Windows.Forms`.

Елементи Thermal Cam адресуються за Qt-іменами (`AutomationId`), наприклад:

| елемент | призначення |
|---|---|
| `stackedWidget_Content` | визначення поточної сторінки |
| `pushButton_LidCaliButton` | запуск Lid calibration |
| `widget_LidGroup` | блокується на час калібрування — сигнал «зайнято» |
| `pushButton_LidDateSave` | запис Lid data |
| `pushButton_ManualFfc` | ShutterCorrection |
| `pushButton_HitBackground` | BackgroundCorrection |
| `radioButton_DataUpdate` | режим Single file на вкладці Data update |
| `comboBox_FileType`, `lineEdit_PathInDevice`, `lineEdit_DataFilePath` | параметри файлу прошивки |
| `pushButton_StartUpdate` | старт запису файлу |
| `progressBar_DataUpdateProcess` | прогрес запису |

## Ліцензія

MIT

using System.Globalization;
using System.Windows;
using System.Windows.Controls;
namespace TelvioIPTV;
public partial class MainWindow
{
    private string _lang="uz";
    private bool _prefs;
    private readonly string[] _codes={"auto","uz","ru","en"};
    private void InitPreferences()
    {
        Locales.SelectedIndex=Math.Max(0,Array.IndexOf(_codes,_store.Language));
        SizeBar.Value=Math.Clamp(_store.TextSize,12,20);
        SmartSwitch.IsChecked=_store.SmartBuffer;
        QualitySwitch.IsChecked=_store.AutoQuality;
        RetrySwitch.IsChecked=_store.Reconnect;
        _prefs=true; ApplyPreferences();
    }
    private void FontChanged(object s,RoutedPropertyChangedEventArgs<double> e)
    {
        if(!_prefs)return;
        _store.TextSize=SizeBar.Value;
        FontSize=SizeBar.Value; Resources["SmallText"]=FontSize-1;
        Persist();
    }
    private void PreferenceChanged(object s,SelectionChangedEventArgs e)
    {
        if(!_prefs || Locales.SelectedIndex<0)return;
        _store.Language=_codes[Locales.SelectedIndex];
        ApplyPreferences(); Persist(); ApplyTheme(); DrawDays(); UpdateInfo(true);
        if(Categories.IsVisible || Categories.Visibility==Visibility.Visible)ShowGroups();
        if(Profile==null)Account.Content=T("＋ Плейлист");
        SaveBtn.Content=Profiles.SelectedIndex<0?T("Қўшиш"):T("Сақлаш");
        StatusText.Text="";
    }
    private void ApplyPreferences()
    {
        _lang=_store.Language=="auto"? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : _store.Language;
        if(_lang is not ("ru" or "uz"))_lang="en";
        FontSize=SizeBar.Value; Resources["SmallText"]=FontSize-1;
        foreach(var key in Words.Keys) Resources["L"+Words[key].id]=T(key);
        _refreshPipLabels?.Invoke();
        _showPipControls?.Invoke();
    }
    private void SeekClick(object s,System.Windows.Input.MouseButtonEventArgs e)=>SeekFraction(e.GetPosition((FrameworkElement)s).X/Math.Max(1,((FrameworkElement)s).ActualWidth));
    private void Rewind(object s,RoutedEventArgs e)=>Jump(-30);
    private string T(string uz)=>Words.TryGetValue(uz,out var v)?_lang=="ru"?v.ru:_lang=="en"?v.en:uz:uz;
    private static readonly Dictionary<string,(int id,string ru,string en)> Words=new() {
        ["Созламалар"]=(1100,"Настройки","Settings"),
        ["Мароқли томоша тилаймиз!"]=(1107,"Приятного просмотра!","Enjoy watching!"),
        ["Ақлли буферлаш"]=(1200,"Умная буферизация","Smart buffer"),
        ["Видео сифатини автоматик танлаш"]=(1201,"Автовыбор качества видео","Automatic video quality"),
        ["Автоматик қайта уланиш"]=(1202,"Автопереподключение","Auto reconnect"),
        ["Буфер"]=(1203,"Буфер","Buffer"),
        ["сон."]=(1204,"с","s"),
        ["Қайта уланмоқда…"]=(1205,"Переподключение…","Reconnecting…"),
        ["Интернет ва эфир"]=(1206,"Интернет и эфир","Network and live TV"),
        ["Сифатни танлаш провайдерга боғлиқ."]=(1207,"Выбор качества зависит от провайдера.","Quality options depend on your provider."),
        ["Ёпиш"]=(1106,"Закрыть","Close"),
        ["Аудио"]=(1101,"Аудио","Audio"),
        ["Субтитрлар"]=(1102,"Субтитры","Subtitles"),
        ["Субтитрларни ўчириш"]=(1103,"Выключить","Off"),
        ["Йўлакчалар топилмади"]=(1104,"Дорожки не найдены","No tracks found"),
        ["Танлаб бўлмади"]=(1105,"Не удалось выбрать дорожку","Track selection failed"),
        ["Автоматик"]=(1001,"Автоматически","Auto"),
        ["Тил"]=(0,"Язык","Language"),
        ["Шрифт"]=(1,"Размер текста","Text size"),
        ["EPG янгилаш"]=(2,"Обновить EPG","Refresh EPG"),
        ["EPG янгиланди"]=(3,"EPG обновлена","EPG updated"),
        ["Асосий овоз"]=(4,"Звук основного канала","Main channel audio"),
        ["PiP овози"]=(5,"Звук PiP","PiP audio"),
        ["Иккала овоз"]=(6,"Оба канала","Both channels"),
        ["Овозсиз"]=(7,"Без звука","Mute both"),
        ["Архив мавжуд эмас"]=(8,"Архив недоступен","Replay unavailable"),
        ["Видео движок тайёр. MPV ишга тушди."]=(9,"Плеер готов","Player ready"),
        ["Видео движок: "]=(10,"Плеер: ","Player: "),
        ["Сақланган маълумотларни очиб бўлмади. Ёзиш тўхтатилди."]=(11,"Данные недоступны. Сохранение отключено.","Data unavailable. Saving disabled."),
        ["Созламаларни сақлаб бўлмади."]=(12,"Ошибка сохранения настроек","Could not save settings"),
        ["Қўшиш"]=(13,"Добавить","Add"),
        ["Сақлаш"]=(14,"Сохранить","Save"),
        ["Плейлист манзилини киритинг."]=(15,"Введите адрес плейлиста","Enter a playlist URL"),
        ["Янги плейлист сифатида сақлансинми?\nҲа — янги қўшиш. Йўқ — танланганини алмаштириш."]=(16,"Сохранить как новый?\nДа — добавить. Нет — заменить выбранный.","Save as new?\nYes to add. No to replace selected."),
        ["Плейлист"]=(17,"Плейлист","Playlist"),
        ["Юкланмоқда…"]=(18,"Загрузка…","Loading…"),
        ["Плейлист очилмади. Манзилни текширинг."]=(19,"Проверьте адрес плейлиста.","Check your playlist address."),
        ["Плейлист ўчирилсинми?"]=(20,"Удалить плейлист?","Delete playlist?"),
        ["＋ Плейлист"]=(21,"＋ Плейлист","＋ Playlist"),
        ["Плейлист қўшинг"]=(22,"Добавьте плейлист","Add a playlist"),
        ["Плейлист юкланмади. Плейлистни текширинг."]=(23,"Ошибка загрузки. Проверьте плейлист.","Load failed. Check your playlist."),
        ["EPG юкланмади"]=(24,"Ошибка загрузки EPG","EPG update failed"),
        ["Барча каналлар"]=(25,"Все каналы","All channels"),
        ["Севимлилар"]=(26,"Избранное","Favorites"),
        ["Охирги кўрилган"]=(27,"Недавние","Recent"),
        ["Категориялар"]=(28,"Категории","Categories"),
        ["Гуруҳсиз"]=(29,"Без группы","Ungrouped"),
        ["Натижалар"]=(30,"Результаты","Results"),
        ["☾  Қора мавзу"]=(31,"☾  Тёмная тема","☾  Dark mode"),
        ["☀  Оқ мавзу"]=(32,"☀  Светлая тема","☀  Light mode"),
        ["Канал очилмади"]=(33,"Канал недоступен","Channel unavailable"),
        ["Архив"]=(34,"Архив","Replay"),
        ["Дастур маълумоти йўқ"]=(35,"Нет телепрограммы","No guide available"),
        ["   ·   Дастур йўқ"]=(36,"   ·   Нет данных","   ·   No listings"),
        ["Канал танланмаган"]=(37,"Канал не выбран","No channel selected"),
        ["★ Севимли"]=(38,"★ В избранном","★ Favorite"),
        ["☆ Севимли"]=(39,"☆ В избранное","☆ Favorite"),
        ["▦  Теледастур"]=(40,"▦  Телепрограмма","▦  TV guide"),
        ["⌕   Барча каналлардан қидириш                         /"]=(41,"⌕   Поиск по всем каналам     /","⌕   Search all channels     /"),
        ["КАТЕГОРИЯЛАР   ⌃"]=(42,"КАТЕГОРИИ   ⌃","CATEGORIES   ⌃"),
        ["Плейлистда гуруҳлар топилмади. Провайдердан категорияли M3U сўранг."]=(43,"Нет групп. Запросите M3U с категориями.","Request an M3U with categories from the provider."),
        ["Каналлар панели эни"]=(44,"Ширина списка","Channel list width"),
        ["Тўлиқ экран"]=(45,"Полный экран","Fullscreen"),
        ["● ЭФИР"]=(46,"● ЭФИР","● LIVE"),
        ["↺ Бошидан"]=(47,"↺ Сначала","↺ Restart"),
        ["Теледастур"]=(48,"Телепрограмма","TV guide"),
        ["Плейлистлар"]=(49,"Плейлисты","Playlists"),
        ["＋ Янги плейлист"]=(50,"＋ Новый плейлист","＋ New playlist"),
        ["▶ Танланганини очиш"]=(51,"▶ Открыть выбранный","▶ Open selected"),
        ["Номи"]=(52,"Название","Name"),
        ["M3U / M3U8 · URL ёки файл"]=(53,"M3U / M3U8 · URL или файл","M3U / M3U8 · URL or file"),
        ["Файл"]=(54,"Файл","File"),
        ["Ўчириш"]=(55,"Удалить","Delete"),
        ["Бекор қилиш"]=(56,"Отмена","Cancel"),
        ["канал"]=(57,"каналов","channels"),
        ["Дастур ҳақида"]=(58,"О программе","About"),
        ["Ҳуқуқ эгаси"]=(59,"Правообладатель","Rights holder"),
        ["Лицензия шартлари"]=(60,"Условия лицензии","License terms"),
        ["Кутубхоналар"]=(61,"Лицензии библиотек","Third-party notices"),
    };
}

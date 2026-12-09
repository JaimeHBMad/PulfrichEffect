%% graficaBTI.m
% Lee el CSV de la prueba BTI (nulling con el tren de barras) y dibuja el
% retraso ajustado frente a la densidad óptica, con su recta de regresión.
%
% El CSV es el que guarda Unity en Resultados/BTI/<participante>/
% (";" separa columnas, "," es el decimal). Los parámetros del estímulo
% (velocidad, nº de barras...) solo vienen en la primera fila.
%
% Retraso (ms) = desfase_final_uv / velocidad_barras * 1000
%   + = ojo izquierdo retrasado, - = ojo derecho retrasado
%   Con OD negativa = filtro en el ojo izquierdo, el retraso debería salir
%   con el mismo signo que la OD (pendiente positiva).
%
% Uso: cambia 'carpeta' y dale a Run. Si 'archivo' está vacío, usa el CSV
% más reciente de la carpeta.
clear; clc; close all;

%% ---------- Configuración ----------
carpeta = 'C:\Users\Surevision_1\TestJaime_HDRP\Resultados\BTI\JHB';   % <-- cambia esto
archivo = '';                % vacío = el CSV más reciente; con o sin .csv
unidad  = 'ms';              % 'ms' = retraso temporal, 'uv' = desfase tal cual lo guarda Unity
mostrarDispersion = false;   % true = barras de ± desviación típica en cada OD

%% ---------- Elegir el archivo ----------
if isempty(archivo)
    lista = dir(fullfile(carpeta, '*.csv'));
    if isempty(lista)
        error('No hay ningún CSV en %s', carpeta);
    end
    [~, iMasNuevo] = max([lista.datenum]);
    archivo = lista(iMasNuevo).name;
end
if ~endsWith(archivo, '.csv'), archivo = [archivo '.csv']; end
ruta = fullfile(carpeta, archivo);

%% ---------- Leer las 16 columnas ----------
nombres = {'ensayo', 'densidad_optica', 'condicion_inicial_uv', 'desfase_inicial_uv', ...
           'desfase_final_uv', 'num_ajustes', 'tiempo_s', 'velocidad_barras', ...
           'velocidades_pares', 'num_pares', 'num_barras', 'semilla', 'ojos_movidos', ...
           'paso_grande_uv', 'paso_pequeno_uv', 'limite_uv'};
% Columnas de texto: llevan un valor por pareja separado por "|" (p. ej. "0,1|-0,1") o una palabra
esTexto = ismember(nombres, {'velocidades_pares', 'num_barras', 'semilla', 'ojos_movidos'});
tipos = repmat({'double'}, 1, numel(nombres));
tipos(esTexto) = {'string'};

opts = delimitedTextImportOptions('NumVariables', numel(nombres), ...
    'Delimiter', ';', 'DataLines', [2 Inf], 'Encoding', 'UTF-8', ...
    'VariableNames', nombres, 'VariableTypes', tipos);
opts = setvaropts(opts, nombres(~esTexto), 'DecimalSeparator', ',');
opts.ExtraColumnsRule = 'ignore';     % por si Unity añade otro ';' al final
opts.EmptyLineRule    = 'skip';

T = readtable(ruta, opts);
T = T(~isnan(T.densidad_optica) & ~isnan(T.desfase_final_uv), :);   % quita filas vacías
fprintf('Leído: %s (%d ensayos)\n', archivo, height(T));

v = T.velocidad_barras(1);   % vueltas/s sin signo (solo viene en la primera fila)
fprintf('Velocidad de las barras: %g vueltas/s | %d parejas | reparto: %s\n', ...
    v, T.num_pares(1), T.ojos_movidos(1));
fprintf('Tiempo medio por ensayo: %.1f s | pulsaciones medias: %.1f\n', ...
    mean(T.tiempo_s), mean(T.num_ajustes));

%% ---------- Valor de cada ensayo ----------
od = T.densidad_optica;
switch lower(unidad)
    case 'ms'
        if isnan(v) || v == 0
            error('velocidad_barras no es válida en la primera fila: no se puede pasar a ms.');
        end
        y = T.desfase_final_uv / v * 1000;
        etiquetaY = 'Retraso (ms)';
        titulo    = 'Retraso según la densidad óptica';
    case 'uv'
        y = T.desfase_final_uv;
        etiquetaY = 'Desfase (UV)';
        titulo    = 'Desfase según la densidad óptica';
    otherwise
        error('unidad tiene que ser ''ms'' o ''uv''.');
end

%% ---------- Media por densidad óptica ----------
[niveles, ~, g] = unique(od);                 % ODs distintas, ordenadas
n     = accumarray(g, 1);                     % ensayos por OD
media = accumarray(g, y, [], @mean);
dt    = accumarray(g, y, [], @std);           % desviación típica
fprintf('\n');
disp(table(niveles, n, media, dt, 'VariableNames', {'OD', 'n', 'media', 'desv_tipica'}));

%% ---------- Recta de regresión ----------
% Se ajusta con todos los ensayos; si cada OD tiene los mismos ensayos, sale
% la misma recta que ajustando solo las medias.
coef = [];
if numel(niveles) >= 2
    coef = polyfit(od, y, 1);                 % y = pendiente * OD + ordenada
    residuos = y - polyval(coef, od);
    R2 = 1 - sum(residuos.^2) / sum((y - mean(y)).^2);
    fprintf('Recta: y = %.4f · OD %+.4f   (R² con todos los ensayos = %.3f)\n', coef(1), coef(2), R2);
    fprintf('Pendiente: %.4f %s por unidad de OD\n', coef(1), unidad);
    fprintf('Valor en OD = 0: %.4f %s (sesgo de partida)\n', coef(2), unidad);
else
    fprintf('Solo hay una densidad óptica: no se puede ajustar una recta.\n');
end

%% ---------- Gráfica ----------
% Ejes simétricos con margen (si las OD llegan a ±0,6, el eje va de -0,8 a 0,8)
limX = ceil(max(abs(niveles)) * 1.3 * 10) / 10;
if limX == 0, limX = 1; end
xs = [-limX limX];

valoresY = media;
if mostrarDispersion, valoresY = [media + dt; media - dt]; end
if ~isempty(coef),    valoresY = [valoresY; polyval(coef, xs)']; end
limY = max(abs(valoresY)) * 1.15;
if isnan(limY) || limY == 0, limY = 1; end

azul = [0.10 0.45 0.85];
figure('Color', 'w', 'Name', archivo);
hold on;
xline(0, 'Color', [0.75 0.75 0.75]);                                 % ejes en el 0
yline(0, 'Color', [0.75 0.75 0.75]);
if ~isempty(coef)
    plot(xs, polyval(coef, xs), 'k-', 'LineWidth', 1);               % recta
end
if mostrarDispersion
    errorbar(niveles, media, dt, 'LineStyle', 'none', 'Color', azul, 'CapSize', 6);
end
plot(niveles, media, 's', 'MarkerSize', 8, ...
    'MarkerFaceColor', azul, 'MarkerEdgeColor', azul);               % media de cada OD
hold off;

xlim(xs);
ylim([-limY limY]);
xlabel('Densidad óptica (OD)');
ylabel(etiquetaY);
title(titulo);

ax = gca;
ax.XGrid = 'off';
ax.YGrid = 'on';
ax.GridColor = [0.85 0.85 0.85];
ax.GridAlpha = 1;
ax.Box = 'off';
ax.TickDir = 'out';
xticklabels(strrep(xticklabels, '.', ','));   % decimales con coma, como en Excel
yticklabels(strrep(yticklabels, '.', ','));

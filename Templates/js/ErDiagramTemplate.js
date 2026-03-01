const templateConfig = window.DataverseToolsTemplateConfig || {};
    const data = templateConfig.data || { entities: [], relationships: [] };
    const svg = document.getElementById('diagram');
    const viewport = document.getElementById('viewport');
    const edgesLayer = document.getElementById('edges');
    const labelsLayer = document.getElementById('labels');
    const nodesLayer = document.getElementById('nodes');
    const stats = document.getElementById('stats');
    const search = document.getElementById('search');
    const solutionSelect = document.getElementById('solutionSelect');
    const loadDiagramButton = document.getElementById('loadDiagram');
    const fitButton = document.getElementById('fit');
    const resetLayoutButton = document.getElementById('resetLayout');
    const saveDiagramButton = document.getElementById('saveDiagram');
    const closeButton = document.getElementById('closeButton');
    const loadForm = document.getElementById('loadForm');
    const entityList = document.getElementById('entityList');
    const selectAllEntitiesButton = document.getElementById('selectAllEntities');
    const clearAllEntitiesButton = document.getElementById('clearAllEntities');
    const progressContainer = document.getElementById('progressContainer');
    const progressText = document.getElementById('progressText');
    const preferredSolutionName = (data.solution && data.solution.toLowerCase() !== 'select a solution')
      ? data.solution
      : '';
    let solutionsLoading = false;
    let shouldShutdownOnUnload = true;

    const state = {
      scale: 1,
      tx: 0,
      ty: 0,
      draggingCanvas: false,
      draggingNodeId: null,
      dragOffsetX: 0,
      dragOffsetY: 0,
      pointerStartX: 0,
      pointerStartY: 0,
      selectedNodeId: null,
      searchText: ''
    };

    const FIELD_LINE_HEIGHT = 18;
    const FIELD_START_Y = 64;
    const CARDINALITY_GROUP_GAP = 18;
    const CARDINALITY_LINE_OFFSET = 7;
    const CARDINALITY_MIN_EDGE_LENGTH = 90;

    const nodes = data.entities
      .slice()
      .sort((a, b) => a.logicalName.localeCompare(b.logicalName))
      .map(entity => ({
        ...entity,
        fields: Array.isArray(entity.fields) ? entity.fields : [],
        fieldsLoaded: Array.isArray(entity.fields),
        fieldsLoading: false,
        fieldLoadError: '',
        fieldCount: Number.isFinite(entity.fieldCount)
          ? entity.fieldCount
          : (Array.isArray(entity.fields) ? entity.fields.length : 0),
        width: 280,
        height: 72,
        expanded: false,
        searchExpanded: false,
        included: true,
        visible: true,
        manuallyMoved: false,
        x: 0,
        y: 0
      }));

    const nodeMap = new Map(nodes.map(n => [n.id, n]));
    const edges = data.relationships
      .map(relationship => ({
        ...relationship,
        fromNode: nodeMap.get(relationship.from),
        toNode: nodeMap.get(relationship.to)
      }))
      .filter(edge => edge.fromNode && edge.toNode);

    stats.textContent = `Entities: ${nodes.length}  |  Relationships: ${edges.length}`;

    const nodeElements = new Map();
    const edgeElements = [];
    const defsRoot = svg.querySelector('defs');

    function createSvgElement(tag, attrs = {}) {
      const element = document.createElementNS('http://www.w3.org/2000/svg', tag);
      Object.entries(attrs).forEach(([key, value]) => element.setAttribute(key, value));
      return element;
    }

    function truncateText(text, maxChars) {
      return DataverseToolsTemplateHelpers.truncateText(text, maxChars);
    }

    function normalizeCardinality(value) {
      return DataverseToolsTemplateHelpers.normalizeCardinality(value);
    }

    function normalizeFieldTypeName(value) {
      return DataverseToolsTemplateHelpers.normalizeFieldTypeName(value);
    }

    function screenToWorld(clientX, clientY) {
      const rect = svg.getBoundingClientRect();
      const x = (clientX - rect.left - state.tx) / state.scale;
      const y = (clientY - rect.top - state.ty) / state.scale;
      return { x, y };
    }

    function getVisibleFields(node) {
      if (!node.fieldsLoaded) {
        if (node.fieldsLoading && node.expanded) {
          return [{ __status: 'loading' }];
        }

        if (node.fieldLoadError && node.expanded) {
          return [{ __status: 'error', message: node.fieldLoadError }];
        }
      }

      if (state.searchText && node.searchExpanded) {
        const matches = (node.fields || []).filter(field => {
          const key = `${field.displayName} ${field.logicalName} ${field.typeName}`.toLowerCase();
          return key.includes(state.searchText);
        });
        return matches.length > 0 ? matches : (node.fields || []);
      }

      if (!node.expanded) {
        return [];
      }

      return node.fields || [];
    }

    function recalcNodeSizes() {
      for (const node of nodes) {
        const fields = getVisibleFields(node);
        const fieldCount = fields.length;
        if (fieldCount === 0) {
          node.height = 72;
          continue;
        }

        node.height = 74 + fieldCount * FIELD_LINE_HEIGHT;
      }
    }

    function isPointInsideNode(x, y, node) {
      return x >= node.x && x <= node.x + node.width && y >= node.y && y <= node.y + node.height;
    }

    function movePointOutOfNodes(x, y, nx, ny, ignoredNodeIds) {
      let adjustedX = x;
      let adjustedY = y;
      for (let attempt = 0; attempt < 8; attempt++) {
        const blocker = nodes.find(node =>
          node.visible
          && !ignoredNodeIds.has(node.id)
          && isPointInsideNode(adjustedX, adjustedY, node));

        if (!blocker) {
          break;
        }

        adjustedX += nx * 10;
        adjustedY += ny * 10;
      }

      return { x: adjustedX, y: adjustedY };
    }

    function computeNodeDegreeMap(visibleNodes) {
      const degreeMap = new Map(visibleNodes.map(node => [node.id, 0]));
      for (const edge of edges) {
        if (!edge.fromNode.visible || !edge.toNode.visible) {
          continue;
        }

        degreeMap.set(edge.fromNode.id, (degreeMap.get(edge.fromNode.id) ?? 0) + 1);
        degreeMap.set(edge.toNode.id, (degreeMap.get(edge.toNode.id) ?? 0) + 1);
      }

      return degreeMap;
    }

    function computeAdjacency(visibleNodes) {
      const adjacency = new Map(visibleNodes.map(node => [node.id, new Set()]));
      for (const edge of edges) {
        if (!edge.fromNode.visible || !edge.toNode.visible) {
          continue;
        }

        adjacency.get(edge.fromNode.id).add(edge.toNode.id);
        adjacency.get(edge.toNode.id).add(edge.fromNode.id);
      }

      return adjacency;
    }

    function layoutNodes(forceRelayout) {
      recalcNodeSizes();
      const visibleNodes = nodes.filter(node => node.visible);
      if (visibleNodes.length === 0) {
        return;
      }

      if (forceRelayout) {
        for (const node of nodes) {
          node.manuallyMoved = false;
        }
      }

      const degreeMap = computeNodeDegreeMap(visibleNodes);
      const adjacency = computeAdjacency(visibleNodes);
      const centerNode = visibleNodes
        .slice()
        .sort((left, right) =>
          (degreeMap.get(right.id) ?? 0) - (degreeMap.get(left.id) ?? 0)
          || right.fieldCount - left.fieldCount
          || left.logicalName.localeCompare(right.logicalName))[0];

      const levels = new Map();
      const queue = [centerNode.id];
      levels.set(centerNode.id, 0);

      while (queue.length > 0) {
        const current = queue.shift();
        const currentLevel = levels.get(current) ?? 0;
        const neighbors = Array.from(adjacency.get(current) ?? []);
        for (const neighbor of neighbors) {
          if (levels.has(neighbor)) {
            continue;
          }

          levels.set(neighbor, currentLevel + 1);
          queue.push(neighbor);
        }
      }

      let disconnectedSeed = (Math.max(...Array.from(levels.values())) || 0) + 1;
      for (const node of visibleNodes) {
        if (!levels.has(node.id)) {
          levels.set(node.id, disconnectedSeed);
          disconnectedSeed++;
        }
      }

      const levelsGrouped = new Map();
      for (const node of visibleNodes) {
        const level = levels.get(node.id) ?? 0;
        if (!levelsGrouped.has(level)) {
          levelsGrouped.set(level, []);
        }
        levelsGrouped.get(level).push(node);
      }

      const baseRadius = 280;
      const ringGap = 260;
      const orderedLevels = Array.from(levelsGrouped.keys()).sort((left, right) => left - right);
      for (const level of orderedLevels) {
        const ringNodes = levelsGrouped.get(level)
          .slice()
          .sort((left, right) =>
            (degreeMap.get(right.id) ?? 0) - (degreeMap.get(left.id) ?? 0)
            || left.logicalName.localeCompare(right.logicalName));

        if (level === 0) {
          const onlyNode = ringNodes[0];
          if (!onlyNode.manuallyMoved || forceRelayout) {
            onlyNode.x = -onlyNode.width / 2;
            onlyNode.y = -onlyNode.height / 2;
          }
          continue;
        }

        const radius = baseRadius + (level - 1) * ringGap;
        const count = ringNodes.length;
        const angleStep = (Math.PI * 2) / Math.max(count, 1);
        const startAngle = -Math.PI / 2;

        for (let index = 0; index < count; index++) {
          const node = ringNodes[index];
          if (node.manuallyMoved && !forceRelayout) {
            continue;
          }

          const angle = startAngle + angleStep * index;
          const x = Math.cos(angle) * radius;
          const y = Math.sin(angle) * radius;
          node.x = x - node.width / 2;
          node.y = y - node.height / 2;
        }
      }
    }

    function draw() {
      for (const edge of edgeElements) {
        const from = edge.data.fromNode;
        const to = edge.data.toNode;

        const fromX = from.x + from.width / 2;
        const fromY = from.y + from.height / 2;
        const toX = to.x + to.width / 2;
        const toY = to.y + to.height / 2;

        edge.line.setAttribute('x1', fromX.toFixed(1));
        edge.line.setAttribute('y1', fromY.toFixed(1));
        edge.line.setAttribute('x2', toX.toFixed(1));
        edge.line.setAttribute('y2', toY.toFixed(1));

        const midX = (fromX + toX) / 2;
        const midY = (fromY + toY) / 2;
        const dx = toX - fromX;
        const dy = toY - fromY;
        const distance = Math.max(Math.sqrt(dx * dx + dy * dy), 1);
        const nx = (-dy / distance) * edge.labelSide;
        const ny = (dx / distance) * edge.labelSide;

        const ignoredNodes = new Set();

        const ux = dx / distance;
        const uy = dy / distance;
        const canRenderCardinality = distance >= edge.minCardinalityDistance;
        const halfGap = edge.cardinalityGroupGap / 2;

        const fromCardPoint = movePointOutOfNodes(
          midX - ux * halfGap + nx * edge.cardinalityLineOffset,
          midY - uy * halfGap + ny * edge.cardinalityLineOffset,
          nx,
          ny,
          ignoredNodes);
        const toCardPoint = movePointOutOfNodes(
          midX + ux * halfGap + nx * edge.cardinalityLineOffset,
          midY + uy * halfGap + ny * edge.cardinalityLineOffset,
          nx,
          ny,
          ignoredNodes);
        const separatorPoint = movePointOutOfNodes(
          midX + nx * edge.cardinalityLineOffset,
          midY + ny * edge.cardinalityLineOffset,
          nx,
          ny,
          ignoredNodes);
        let angle = Math.atan2(dy, dx) * 180 / Math.PI;
        if (angle > 90 || angle < -90) {
          angle += 180;
        }

        if (canRenderCardinality) {
          edge.cardFrom.setAttribute('x', fromCardPoint.x.toFixed(1));
          edge.cardFrom.setAttribute('y', (fromCardPoint.y - 3).toFixed(1));
          edge.cardFrom.setAttribute('transform', `rotate(${angle.toFixed(2)} ${fromCardPoint.x.toFixed(1)} ${(fromCardPoint.y - 3).toFixed(1)})`);

          edge.cardTo.setAttribute('x', toCardPoint.x.toFixed(1));
          edge.cardTo.setAttribute('y', (toCardPoint.y - 3).toFixed(1));
          edge.cardTo.setAttribute('transform', `rotate(${angle.toFixed(2)} ${toCardPoint.x.toFixed(1)} ${(toCardPoint.y - 3).toFixed(1)})`);

          edge.cardSeparator.setAttribute('x', separatorPoint.x.toFixed(1));
          edge.cardSeparator.setAttribute('y', (separatorPoint.y - 3).toFixed(1));
          edge.cardSeparator.setAttribute('transform', `rotate(${angle.toFixed(2)} ${separatorPoint.x.toFixed(1)} ${(separatorPoint.y - 3).toFixed(1)})`);
        }

        if (edge.label) {
          const labelOffset = edge.labelOffset;
          const labelPoint = movePointOutOfNodes(midX + nx * labelOffset, midY + ny * labelOffset, nx, ny, ignoredNodes);
          edge.label.setAttribute('x', labelPoint.x.toFixed(1));
          edge.label.setAttribute('y', labelPoint.y.toFixed(1));
          edge.label.setAttribute('transform', `rotate(${angle.toFixed(2)} ${labelPoint.x.toFixed(1)} ${labelPoint.y.toFixed(1)})`);
        }

        const visible = from.visible && to.visible;
        edge.line.style.display = visible ? 'block' : 'none';
        if (edge.label) {
          edge.label.style.display = visible ? 'block' : 'none';
        }
        const showCardinality = visible && canRenderCardinality;
        edge.cardFrom.style.display = showCardinality ? 'block' : 'none';
        edge.cardTo.style.display = showCardinality ? 'block' : 'none';
        edge.cardSeparator.style.display = showCardinality ? 'block' : 'none';
      }

      for (const node of nodes) {
        const handles = nodeElements.get(node.id);
        if (!handles) continue;

        handles.group.setAttribute('transform', `translate(${node.x.toFixed(1)}, ${node.y.toFixed(1)})`);
        handles.group.style.display = node.visible ? 'block' : 'none';
        handles.group.classList.toggle('selected', state.selectedNodeId === node.id);
        handles.outerRect.setAttribute('width', String(node.width));
        handles.outerRect.setAttribute('height', String(node.height));
        handles.headerRect.setAttribute('width', String(node.width));
        handles.clipRect.setAttribute('width', String(Math.max(0, node.width - 12)));
        handles.clipRect.setAttribute('height', String(Math.max(0, node.height - 46)));

        const fields = getVisibleFields(node);
        while (handles.fieldNodes.length < fields.length) {
          const fieldText = createSvgElement('text', { class: 'field' });
          handles.fieldsGroup.appendChild(fieldText);
          handles.fieldNodes.push(fieldText);
        }

        handles.toggle.textContent = (node.expanded || node.searchExpanded) ? '−' : '+';
        handles.subTitle.textContent = `${node.logicalName} (${node.fieldCount} fields)`;
        const maxFieldChars = Math.max(16, Math.floor((node.width - 24) / 6.2));

        for (let i = 0; i < handles.fieldNodes.length; i++) {
          const element = handles.fieldNodes[i];
          if (i >= fields.length) {
            element.style.display = 'none';
            continue;
          }

          const field = fields[i];
          element.style.display = 'block';
          element.setAttribute('x', '10');
          element.setAttribute('y', String(FIELD_START_Y + i * FIELD_LINE_HEIGHT));
          if (field.__status === 'loading') {
            element.setAttribute('class', 'field');
            element.replaceChildren(document.createTextNode('Loading fields...'));
            continue;
          }

          if (field.__status === 'error') {
            element.setAttribute('class', 'field match');
            element.replaceChildren(document.createTextNode(`Field load failed: ${truncateText(field.message || 'Unknown error', Math.max(10, maxFieldChars - 18))}`));
            continue;
          }

          const isMatch = state.searchText && (`${field.displayName} ${field.logicalName}`.toLowerCase().includes(state.searchText));
          element.setAttribute('class', isMatch ? 'field match' : 'field');

          const fieldType = normalizeFieldTypeName(field.typeName);
          const fullFieldText = `${field.displayName} (${field.logicalName}) : ${fieldType}`;
          const tooltipText = `Display Name: ${field.displayName}\nLogical Name: ${field.logicalName}\nType: ${fieldType}`;
          const tooltip = createSvgElement('title');
          tooltip.textContent = tooltipText;
          element.replaceChildren(tooltip, document.createTextNode(truncateText(fullFieldText, maxFieldChars)));
        }
      }

      viewport.setAttribute('transform', `translate(${state.tx} ${state.ty}) scale(${state.scale})`);
    }

    function setProgressVisible(visible, message) {
      if (!progressContainer) {
        return;
      }

      if (message && progressText) {
        progressText.textContent = message;
      }

      progressContainer.style.display = visible ? 'block' : 'none';
    }

    function runWithProgress(message, callback) {
      setProgressVisible(true, message);
      requestAnimationFrame(() => {
        try {
          callback();
        } finally {
          setProgressVisible(false);
          updateControlState();
        }
      });
    }

    async function ensureNodeFieldsLoaded(node) {
      if (!node || node.fieldsLoaded || node.fieldsLoading) {
        return;
      }

      const solutionName = data.solution || '';
      if (!solutionName || !node.logicalName) {
        node.fields = [];
        node.fieldsLoaded = true;
        node.fieldLoadError = '';
        return;
      }

      node.fieldsLoading = true;
      node.fieldLoadError = '';
      draw();

      try {
        const response = await fetch(`/api/entityfields?solution=${encodeURIComponent(solutionName)}&entity=${encodeURIComponent(node.logicalName)}`, { method: 'GET' });
        const payload = await response.json();
        if (!payload.success) {
          throw new Error(payload.error || 'Unknown error');
        }

        node.fields = Array.isArray(payload.fields) ? payload.fields : [];
        node.fieldsLoaded = true;
        node.fieldCount = node.fields.length;
      } catch (error) {
        node.fieldLoadError = (error && error.message) ? error.message : 'Unknown error';
      } finally {
        node.fieldsLoading = false;
        layoutNodes(false);
        draw();
      }
    }

    function updateControlState() {
      const hasSelectedSolution = !!(solutionSelect && solutionSelect.value && solutionSelect.value.trim().length > 0);
      const hasNodes = nodes.length > 0;
      const hasVisibleNodes = nodes.some(node => node.visible);
      const canSelectAll = nodes.some(node => !node.included);
      const canClearAll = nodes.some(node => node.included);

      if (loadDiagramButton) {
        loadDiagramButton.disabled = solutionsLoading || !hasSelectedSolution;
      }

      if (solutionSelect) {
        solutionSelect.disabled = solutionsLoading;
      }

      if (fitButton) {
        fitButton.disabled = !hasVisibleNodes;
      }

      if (resetLayoutButton) {
        resetLayoutButton.disabled = !hasVisibleNodes;
      }

      if (saveDiagramButton) {
        saveDiagramButton.disabled = !hasVisibleNodes;
      }

      if (search) {
        search.disabled = !hasNodes;
      }

      if (selectAllEntitiesButton) {
        selectAllEntitiesButton.disabled = !hasNodes || !canSelectAll;
      }

      if (clearAllEntitiesButton) {
        clearAllEntitiesButton.disabled = !hasNodes || !canClearAll;
      }
    }

    function applyFilter(text) {
      runWithProgress('Refreshing diagram...', () => {
        const filter = text.trim().toLowerCase();
        state.searchText = filter;

        for (const node of nodes) {
          const entityKey = `${node.label} ${node.logicalName} ${node.schemaName}`.toLowerCase();
          const entityMatch = !filter || entityKey.includes(filter);
          const fieldMatches = (node.fieldsLoaded ? node.fields : []).filter(field => {
            const fieldKey = `${field.displayName} ${field.logicalName} ${field.typeName}`.toLowerCase();
            return filter && fieldKey.includes(filter);
          });

          node.visible = node.included && (entityMatch || fieldMatches.length > 0);
          node.searchExpanded = filter.length > 0 && fieldMatches.length > 0;
        }

        renderEntityList();
        layoutNodes(true);
        draw();
      });
    }

    async function loadSolutions() {
      if (!solutionSelect) {
        return;
      }

      solutionsLoading = true;
      updateControlState();
      setProgressVisible(true, 'Loading solutions...');

      try {
        const response = await fetch('/api/solutions', { method: 'GET' });
        const payload = await response.json();
        if (!payload.success) {
          throw new Error(payload.error || 'Solution retrieval failed.');
        }

        const solutions = (Array.isArray(payload.solutions) ? payload.solutions : [])
          .slice()
          .sort((left, right) => {
            const leftUnique = (left && left.uniqueName) ? String(left.uniqueName) : '';
            const rightUnique = (right && right.uniqueName) ? String(right.uniqueName) : '';
            const leftFriendly = (left && left.friendlyName) ? String(left.friendlyName) : '';
            const rightFriendly = (right && right.friendlyName) ? String(right.friendlyName) : '';
            const leftLabel = leftFriendly ? `${leftFriendly} (${leftUnique})` : leftUnique;
            const rightLabel = rightFriendly ? `${rightFriendly} (${rightUnique})` : rightUnique;
            return leftLabel.localeCompare(rightLabel, undefined, { sensitivity: 'base' });
          });
        solutionSelect.innerHTML = '';

        const placeholder = document.createElement('option');
        placeholder.value = '';
        placeholder.textContent = '-- Select Solution --';
        solutionSelect.appendChild(placeholder);

        let matchedPreferred = false;
        for (const solution of solutions) {
          const uniqueName = (solution && solution.uniqueName) ? String(solution.uniqueName) : '';
          if (!uniqueName) {
            continue;
          }

          const option = document.createElement('option');
          option.value = uniqueName;
          const friendlyName = (solution && solution.friendlyName) ? String(solution.friendlyName) : '';
          option.textContent = friendlyName ? `${friendlyName} (${uniqueName})` : uniqueName;
          solutionSelect.appendChild(option);

          if (preferredSolutionName && uniqueName.localeCompare(preferredSolutionName, undefined, { sensitivity: 'accent' }) === 0) {
            matchedPreferred = true;
          }
        }

        if (preferredSolutionName && matchedPreferred) {
          solutionSelect.value = preferredSolutionName;
        }
      } catch (error) {
        solutionSelect.innerHTML = '';
        const placeholder = document.createElement('option');
        placeholder.value = '';
        placeholder.textContent = '-- Select Solution --';
        solutionSelect.appendChild(placeholder);
      } finally {
        solutionsLoading = false;
        setProgressVisible(false);
        updateControlState();
      }
    }

    function renderEntityList() {
      const filter = state.searchText;
      const listItems = nodes
        .slice()
        .sort((left, right) => left.logicalName.localeCompare(right.logicalName))
        .filter(node => {
          if (!filter) {
            return true;
          }

          const entityKey = `${node.label} ${node.logicalName} ${node.schemaName}`.toLowerCase();
          const fieldMatch = node.fieldsLoaded && node.fields.some(field => (`${field.displayName} ${field.logicalName} ${field.typeName}`).toLowerCase().includes(filter));
          return entityKey.includes(filter) || fieldMatch;
        });

      entityList.innerHTML = '';
      if (listItems.length === 0) {
        const empty = document.createElement('div');
        empty.className = 'entity-empty';
        empty.textContent = 'No entities match current filter.';
        entityList.appendChild(empty);
        return;
      }

      for (const node of listItems) {
        const item = document.createElement('label');
        item.className = 'entity-item';

        const checkbox = document.createElement('input');
        checkbox.type = 'checkbox';
        checkbox.checked = node.included;
        checkbox.addEventListener('change', () => {
          node.included = checkbox.checked;
          applyFilter(search.value);
        });

        const name = document.createElement('span');
        name.className = 'name';
        name.textContent = `${node.label} (${node.logicalName})`;

        item.appendChild(checkbox);
        item.appendChild(name);
        entityList.appendChild(item);
      }
    }

    function fitToScreen() {
      const visibleNodes = nodes.filter(node => node.visible);
      if (visibleNodes.length === 0) {
        return;
      }

      let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
      for (const node of visibleNodes) {
        minX = Math.min(minX, node.x);
        minY = Math.min(minY, node.y);
        maxX = Math.max(maxX, node.x + node.width);
        maxY = Math.max(maxY, node.y + node.height);
      }

      const rect = svg.getBoundingClientRect();
      const width = Math.max(maxX - minX, 1);
      const height = Math.max(maxY - minY, 1);
      const scaleX = (rect.width * 0.9) / width;
      const scaleY = (rect.height * 0.9) / height;
      state.scale = Math.max(0.2, Math.min(2, Math.min(scaleX, scaleY)));

      const contentCenterX = (minX + maxX) / 2;
      const contentCenterY = (minY + maxY) / 2;
      state.tx = rect.width / 2 - contentCenterX * state.scale;
      state.ty = rect.height / 2 - contentCenterY * state.scale;
      draw();
    }

    function getDiagramBounds() {
      const visibleNodes = nodes.filter(node => node.visible);
      if (visibleNodes.length === 0) {
        return null;
      }

      let minX = Infinity;
      let minY = Infinity;
      let maxX = -Infinity;
      let maxY = -Infinity;

      function includePoint(x, y) {
        minX = Math.min(minX, x);
        minY = Math.min(minY, y);
        maxX = Math.max(maxX, x);
        maxY = Math.max(maxY, y);
      }

      for (const node of visibleNodes) {
        includePoint(node.x, node.y);
        includePoint(node.x + node.width, node.y + node.height);
      }

      for (let index = 0; index < edges.length; index++) {
        const edge = edges[index];
        if (!edge.fromNode.visible || !edge.toNode.visible) {
          continue;
        }

        const fromX = edge.fromNode.x + edge.fromNode.width / 2;
        const fromY = edge.fromNode.y + edge.fromNode.height / 2;
        const toX = edge.toNode.x + edge.toNode.width / 2;
        const toY = edge.toNode.y + edge.toNode.height / 2;
        includePoint(fromX, fromY);
        includePoint(toX, toY);

        const midX = (fromX + toX) / 2;
        const midY = (fromY + toY) / 2;
        const dx = toX - fromX;
        const dy = toY - fromY;
        const distance = Math.max(Math.sqrt(dx * dx + dy * dy), 1);
        const labelSide = index % 2 === 0 ? 1 : -1;
        const nx = (-dy / distance) * labelSide;
        const ny = (dx / distance) * labelSide;
        if (distance >= CARDINALITY_MIN_EDGE_LENGTH) {
          const ux = dx / distance;
          const uy = dy / distance;
          const halfGap = CARDINALITY_GROUP_GAP / 2;
          const fromCardX = midX - ux * halfGap + nx * CARDINALITY_LINE_OFFSET;
          const fromCardY = midY - uy * halfGap + ny * CARDINALITY_LINE_OFFSET;
          includePoint(fromCardX, fromCardY);

          const toCardX = midX + ux * halfGap + nx * CARDINALITY_LINE_OFFSET;
          const toCardY = midY + uy * halfGap + ny * CARDINALITY_LINE_OFFSET;
          includePoint(toCardX, toCardY);

          const separatorX = midX + nx * CARDINALITY_LINE_OFFSET;
          const separatorY = midY + ny * CARDINALITY_LINE_OFFSET;
          includePoint(separatorX, separatorY);
        }

        if (data.showRelationshipLabels) {
          const labelOffset = 10 * labelSide;
          includePoint(midX + nx * labelOffset, midY + ny * labelOffset);
          includePoint(midX - nx * labelOffset, midY - ny * labelOffset);
        }
      }

      return { minX, minY, maxX, maxY };
    }

    function saveDiagram() {
      const bounds = getDiagramBounds();
      if (!bounds) {
        return;
      }

      const padding = 60;
      const exportWidth = Math.max(1, Math.ceil((bounds.maxX - bounds.minX) + padding * 2));
      const exportHeight = Math.max(1, Math.ceil((bounds.maxY - bounds.minY) + padding * 2));

      const svgClone = svg.cloneNode(true);
      svgClone.setAttribute('xmlns', 'http://www.w3.org/2000/svg');
      svgClone.setAttribute('xmlns:xlink', 'http://www.w3.org/1999/xlink');
      svgClone.setAttribute('width', String(exportWidth));
      svgClone.setAttribute('height', String(exportHeight));
      svgClone.setAttribute('viewBox', `0 0 ${exportWidth} ${exportHeight}`);

      const cloneViewport = svgClone.querySelector('#viewport');
      if (cloneViewport) {
        const offsetX = padding - bounds.minX;
        const offsetY = padding - bounds.minY;
        cloneViewport.setAttribute('transform', `translate(${offsetX} ${offsetY}) scale(1)`);
      }

      const exportStyle = document.createElementNS('http://www.w3.org/2000/svg', 'style');
      exportStyle.textContent = `
        .node rect { fill: #ffffff; stroke: #2a5aa5; stroke-width: 1.3; rx: 7; ry: 7; }
        .node .header { fill: #e9f1fe; stroke: #2a5aa5; stroke-width: 1.3; }
        .node text { font-size: 12px; fill: #0d1b2a; font-family: Segoe UI, Arial, sans-serif; }
        .node.selected rect { stroke: #ca6702; stroke-width: 2.4; }
        .node .toggle { font-size: 13px; font-weight: bold; }
        .node .field { font-size: 11px; fill: #334155; font-family: Segoe UI, Arial, sans-serif; }
        .node .field.match { fill: #b45309; font-weight: 600; }
        .edge { stroke: #5c677d; stroke-width: 1.4; fill: none; }
        .edge.nn { stroke-dasharray: 6 4; }
        .edge-label { font-size: 10px; fill: #3a3a3a; font-family: Segoe UI, Arial, sans-serif; }
        .card-label { font-size: 11px; fill: #1f2937; font-weight: 600; font-family: Segoe UI, Arial, sans-serif; }
      `;

      const defs = svgClone.querySelector('defs');
      if (defs) {
        defs.appendChild(exportStyle);
      } else {
        svgClone.insertBefore(exportStyle, svgClone.firstChild);
      }

      const serialized = new XMLSerializer().serializeToString(svgClone);
      const svgBlob = new Blob([serialized], { type: 'image/svg+xml;charset=utf-8' });
      const url = URL.createObjectURL(svgBlob);
      const image = new Image();

      image.onload = async () => {
        const scaleFactor = 2;
        const canvas = document.createElement('canvas');
        canvas.width = exportWidth * scaleFactor;
        canvas.height = exportHeight * scaleFactor;
        const context = canvas.getContext('2d');
        context.scale(scaleFactor, scaleFactor);
        context.fillStyle = '#ffffff';
        context.fillRect(0, 0, exportWidth, exportHeight);
        context.drawImage(image, 0, 0, exportWidth, exportHeight);

        const safeName = (data.solution || 'diagram').replace(/[^a-z0-9-_]+/gi, '_');
        const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/png'));
        if (!(blob instanceof Blob)) {
          alert('Unable to export diagram as PNG.');
          URL.revokeObjectURL(url);
          return;
        }

        if (typeof window.showSaveFilePicker === 'function') {
          try {
            const handle = await window.showSaveFilePicker({
              suggestedName: `${safeName}_er-diagram.png`,
              types: [{ description: 'PNG Image', accept: { 'image/png': ['.png'] } }]
            });
            const writable = await handle.createWritable();
            await writable.write(blob);
            await writable.close();
          } catch (error) {
            if (!error || error.name !== 'AbortError') {
              const link = document.createElement('a');
              link.download = `${safeName}_er-diagram.png`;
              link.href = URL.createObjectURL(blob);
              link.click();
              setTimeout(() => URL.revokeObjectURL(link.href), 5000);
            }
          }
        } else {
          const link = document.createElement('a');
          link.download = `${safeName}_er-diagram.png`;
          link.href = URL.createObjectURL(blob);
          link.click();
          setTimeout(() => URL.revokeObjectURL(link.href), 5000);
        }

        URL.revokeObjectURL(url);
      };

      image.onerror = () => {
        URL.revokeObjectURL(url);
        alert('Unable to export diagram as PNG.');
      };

      image.src = url;
    }

    for (let index = 0; index < edges.length; index++) {
      const edge = edges[index];
      const line = createSvgElement('line', {
        class: `edge ${edge.type === 'N:N' ? 'nn' : ''}`,
        'marker-end': 'url(#arrow-head)'
      });

      const labelText = edge.type === 'N:N'
        ? `${edge.schemaName} (${edge.type})`
        : `${edge.schemaName} (${edge.type}${edge.attributeName ? `: ${edge.attributeName}` : ''})`;
      const title = createSvgElement('title');
      title.textContent = labelText;
      line.appendChild(title);

      let label = null;
      if (data.showRelationshipLabels) {
        label = createSvgElement('text', {
          class: 'edge-label',
          'text-anchor': 'middle'
        });
        label.textContent = labelText;
        labelsLayer.appendChild(label);
      }

      const cardFrom = createSvgElement('text', {
        class: 'card-label',
        'text-anchor': 'middle'
      });

      const cardTo = createSvgElement('text', {
        class: 'card-label',
        'text-anchor': 'middle'
      });

      const cardSeparator = createSvgElement('text', {
        class: 'card-label',
        'text-anchor': 'middle'
      });

      cardFrom.textContent = normalizeCardinality(edge.fromCardinality) || '?';
      cardSeparator.textContent = ':';
      cardTo.textContent = normalizeCardinality(edge.toCardinality) || '?';

      edgesLayer.appendChild(line);
      labelsLayer.appendChild(cardFrom);
      labelsLayer.appendChild(cardSeparator);
      labelsLayer.appendChild(cardTo);
      edgeElements.push({
        line,
        label,
        cardFrom,
        cardSeparator,
        cardTo,
        labelSide: index % 2 === 0 ? 1 : -1,
        cardinalityOffset: CARDINALITY_LINE_OFFSET,
        cardinalityLineOffset: CARDINALITY_LINE_OFFSET,
        cardinalityGroupGap: CARDINALITY_GROUP_GAP,
        minCardinalityDistance: CARDINALITY_MIN_EDGE_LENGTH,
        labelOffset: index % 2 === 0 ? 10 : -10,
        data: edge
      });
    }

    for (const node of nodes) {
      const group = createSvgElement('g', { class: 'node' });
      const clipPathId = `fields-clip-${node.id.replace(/[^a-z0-9_-]/gi, '_')}`;
      const clipPath = createSvgElement('clipPath', { id: clipPathId });
      const clipRect = createSvgElement('rect', { x: '6', y: '42', width: String(node.width - 12), height: String(Math.max(0, node.height - 46)) });
      clipPath.appendChild(clipRect);
      defsRoot.appendChild(clipPath);

      const outerRect = createSvgElement('rect', {
        width: String(node.width),
        height: String(node.height)
      });

      const headerRect = createSvgElement('rect', {
        class: 'header',
        x: '0',
        y: '0',
        width: String(node.width),
        height: '38'
      });

      const line1 = createSvgElement('text', { x: '10', y: '16' });
      line1.textContent = node.label;
      const line2 = createSvgElement('text', { x: '10', y: '31' });
      line2.textContent = `${node.logicalName} (${node.fieldCount} fields)`;

      const toggle = createSvgElement('text', { x: String(node.width - 16), y: '20', class: 'toggle' });
      toggle.textContent = '+';

      const fieldsGroup = createSvgElement('g', { class: 'fields', 'clip-path': `url(#${clipPathId})` });

      group.appendChild(outerRect);
      group.appendChild(headerRect);
      group.appendChild(line1);
      group.appendChild(line2);
      group.appendChild(toggle);
      group.appendChild(fieldsGroup);
      nodesLayer.appendChild(group);

      function startNodeDrag(event) {
        event.stopPropagation();
        state.selectedNodeId = node.id;
        state.draggingCanvas = false;
        state.draggingNodeId = node.id;
        const world = screenToWorld(event.clientX, event.clientY);
        state.dragOffsetX = world.x - node.x;
        state.dragOffsetY = world.y - node.y;
        svg.setPointerCapture(event.pointerId);
        draw();
      }

      toggle.addEventListener('click', async event => {
        event.stopPropagation();
        const nextExpanded = !node.expanded;
        node.expanded = nextExpanded;
        if (nextExpanded && !node.fieldsLoaded && !node.fieldsLoading) {
          await ensureNodeFieldsLoaded(node);
        }
        layoutNodes(false);
        draw();
      });

      toggle.addEventListener('pointerdown', event => {
        event.stopPropagation();
      });

      headerRect.addEventListener('pointerdown', startNodeDrag);
      line1.addEventListener('pointerdown', startNodeDrag);
      line2.addEventListener('pointerdown', startNodeDrag);

      group.addEventListener('click', event => {
        event.stopPropagation();
        state.selectedNodeId = node.id;
        draw();
      });

      group.addEventListener('pointerdown', event => {
        event.stopPropagation();
      });

      nodeElements.set(node.id, {
        group,
        outerRect,
        headerRect,
        clipRect,
        subTitle: line2,
        toggle,
        fieldsGroup,
        fieldNodes: []
      });
    }

    svg.addEventListener('pointerdown', event => {
      state.selectedNodeId = null;
      state.draggingCanvas = true;
      state.draggingNodeId = null;
      state.pointerStartX = event.clientX;
      state.pointerStartY = event.clientY;
      svg.setPointerCapture(event.pointerId);
      draw();
    });

    svg.addEventListener('pointermove', event => {
      if (state.draggingNodeId) {
        const node = nodeMap.get(state.draggingNodeId);
        if (node) {
          const world = screenToWorld(event.clientX, event.clientY);
          node.x = world.x - state.dragOffsetX;
          node.y = world.y - state.dragOffsetY;
          node.manuallyMoved = true;
          draw();
        }
        return;
      }

      if (state.draggingCanvas) {
        state.tx += event.clientX - state.pointerStartX;
        state.ty += event.clientY - state.pointerStartY;
        state.pointerStartX = event.clientX;
        state.pointerStartY = event.clientY;
        draw();
      }
    });

    svg.addEventListener('pointerup', () => {
      state.draggingCanvas = false;
      state.draggingNodeId = null;
    });

    svg.addEventListener('wheel', event => {
      event.preventDefault();
      const zoomFactor = event.deltaY < 0 ? 1.08 : 0.92;
      const rect = svg.getBoundingClientRect();
      const cx = event.clientX - rect.left;
      const cy = event.clientY - rect.top;
      const worldX = (cx - state.tx) / state.scale;
      const worldY = (cy - state.ty) / state.scale;

      const nextScale = Math.max(0.15, Math.min(3, state.scale * zoomFactor));
      state.tx = cx - worldX * nextScale;
      state.ty = cy - worldY * nextScale;
      state.scale = nextScale;
      draw();
    }, { passive: false });

    search.addEventListener('input', () => applyFilter(search.value));
    if (solutionSelect) {
      solutionSelect.addEventListener('change', updateControlState);
    }
    window.addEventListener('beforeunload', () => {
      if (!shouldShutdownOnUnload) {
        return;
      }

      if (window.DataverseToolsTemplate && window.DataverseToolsTemplate.requestShutdown) {
        window.DataverseToolsTemplate.requestShutdown('/api/shutdown', true);
      }
    });
    if (loadForm) {
      loadForm.addEventListener('submit', () => {
        shouldShutdownOnUnload = false;
        setProgressVisible(true, 'Loading entities and relationships...');
      });
    }
    fitButton.addEventListener('click', fitToScreen);
    resetLayoutButton.addEventListener('click', () => {
      runWithProgress('Resetting layout...', () => {
        layoutNodes(true);
        fitToScreen();
      });
    });
    saveDiagramButton.addEventListener('click', saveDiagram);
    selectAllEntitiesButton.addEventListener('click', () => {
      for (const node of nodes) {
        node.included = true;
      }
      applyFilter(search.value);
    });
    clearAllEntitiesButton.addEventListener('click', () => {
      for (const node of nodes) {
        node.included = false;
      }
      applyFilter(search.value);
    });
    if (closeButton) {
      closeButton.addEventListener('click', async () => {
        shouldShutdownOnUnload = false;
        let shutdownRequested = false;
        if (window.DataverseToolsTemplateUi) {
          await window.DataverseToolsTemplateUi.shutdownAndClose('/api/shutdown');
          shutdownRequested = true;
        }

        if (!shutdownRequested && window.DataverseToolsTemplate && window.DataverseToolsTemplate.requestShutdown) {
          await window.DataverseToolsTemplate.requestShutdown('/api/shutdown', false);
        }

        window.close();
        window.open('', '_self');
        window.close();
        window.location.replace('about:blank');
      });
    }

    runWithProgress('Building ER diagram...', () => {
      layoutNodes(true);
      renderEntityList();
      fitToScreen();
      draw();
    });
    updateControlState();
    loadSolutions();
